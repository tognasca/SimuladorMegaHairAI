using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using SimuladorMegaHair.Infrastructure.Data;

namespace SimuladorMegaHair.Api.Services;

public sealed class CreditosSimulacao(AppDbContext db, IConfiguration config, PainelPiloto painel, ExperienceService experience)
{
    public bool Ativo => config.GetValue<bool>("Creditos:Ativo");
    public static string? Carteira(string token)
    {
        if (token.Length != 64 || !token.All(char.IsAsciiHexDigit)) return null;
        return Convert.ToHexString(SHA256.HashData(Convert.FromHexString(token)));
    }

    public enum Reserva { Bloqueada, Gratis, Paga }

    public async Task<Reserva> ReservarAsync(string carteira, Guid id, CancellationToken ct)
    {
        await ReconciliarExpiradasAsync(ct);
        var ajustes = await painel.LerAsync(ct);
        if (!ajustes.PublicoAtivo) return Reserva.Bloqueada;
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO simulador_creditos_carteira (chave) VALUES ({carteira}) ON CONFLICT DO NOTHING
            """, ct);

        var gratuita = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE simulador_creditos_carteira SET gratuito_usado = true
            WHERE chave = {carteira} AND gratuito_usado = false
            """, ct);
        if (gratuita == 1 && ajustes.LimiteDiario > 0)
        {
            var limitada = await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO simulador_creditos_dia (dia, usadas)
                VALUES ((now() AT TIME ZONE 'America/Sao_Paulo')::date, 1)
                ON CONFLICT (dia) DO UPDATE SET usadas = simulador_creditos_dia.usadas + 1
                WHERE simulador_creditos_dia.usadas < {ajustes.LimiteDiario}
                """, ct);
            if (limitada == 1)
            {
                await RegistrarReservaAsync(carteira, id, true, ct);
                await tx.CommitAsync(ct);
                return Reserva.Gratis;
            }
        }

        if (gratuita == 1)
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE simulador_creditos_carteira SET gratuito_usado = false WHERE chave = {carteira}
                """, ct);

        var lote = (await db.Database.SqlQuery<Guid>($"""
            SELECT id AS "Value" FROM simulador_creditos_pix
            WHERE carteira={carteira} AND restantes>0 AND expira_creditos>now()
            ORDER BY expira_creditos,id LIMIT 1 FOR UPDATE
            """).ToListAsync(ct)).SingleOrDefault();
        var paga = Ativo ? await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE simulador_creditos_carteira SET saldo = saldo - 1
            WHERE chave = {carteira} AND saldo > 0
            """, ct) : 0;
        if (paga == 1)
        {
            await RegistrarReservaAsync(carteira, id, false, ct);
            if(lote!=Guid.Empty)
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE simulador_creditos_pix SET restantes=restantes-1 WHERE id={lote};
                    UPDATE simulador_creditos_reserva SET pedido={lote} WHERE id={id}
                    """,ct);
        }
        await tx.CommitAsync(ct);
        return paga == 1 ? Reserva.Paga : Reserva.Bloqueada;
    }

    private Task RegistrarReservaAsync(string carteira, Guid id, bool gratuita, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO simulador_creditos_reserva (id, carteira, gratuita)
            VALUES ({id}, {carteira}, {gratuita})
            """, ct);

    public async Task ConfirmarAsync(Guid id, CancellationToken ct)
    {
        var removida = await db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM simulador_creditos_reserva WHERE id = {id} AND expira > now()
            """, ct);
        if (removida != 1)
            throw new InvalidOperationException("A reserva de geração expirou.");
    }

    public Task EstornarAsync(Guid id) => ReconciliarReservasAsync(id, CancellationToken.None);

    public async Task ReconciliarExpiradasAsync(CancellationToken ct)
    {
        await ReconciliarReservasAsync(null,ct);
        await db.Database.ExecuteSqlRawAsync("""
            WITH vencidos AS (
                SELECT id,restantes FROM simulador_creditos_pix WHERE restantes>0 AND expira_creditos<=now() FOR UPDATE
            ), baixas AS (
                UPDATE simulador_creditos_pix p SET restantes=0 FROM vencidos v WHERE p.id=v.id
                RETURNING p.carteira,v.restantes
            ), totais AS (SELECT carteira,sum(restantes)::int AS total FROM baixas GROUP BY carteira)
            UPDATE simulador_creditos_carteira c SET saldo=greatest(0,saldo-t.total)
            FROM totais t WHERE c.chave=t.carteira
            """,ct);
    }

    private Task ReconciliarReservasAsync(Guid? id, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            WITH removidas AS (
                DELETE FROM simulador_creditos_reserva
                WHERE id = {id.GetValueOrDefault()} OR expira <= now()
                RETURNING carteira, gratuita, pedido
            ), lotes AS (
                SELECT pedido,count(*)::int AS qtd FROM removidas WHERE pedido IS NOT NULL GROUP BY pedido
            ), devolvidos AS (
                UPDATE simulador_creditos_pix p SET restantes=p.restantes+l.qtd
                FROM lotes l WHERE p.id=l.pedido AND p.expira_creditos>now() AND p.estorno<p.valor
                RETURNING p.id
            ), total AS (
                SELECT carteira, bool_or(gratuita) AS gratuita,
                       CAST(count(*) FILTER (WHERE NOT gratuita AND (pedido IS NULL OR d.id IS NOT NULL)) AS integer) AS pagas
                FROM removidas LEFT JOIN devolvidos d ON d.id=pedido GROUP BY carteira
            )
            UPDATE simulador_creditos_carteira AS c
            SET gratuito_usado = c.gratuito_usado AND NOT t.gratuita,
                saldo = c.saldo + t.pagas
            FROM total AS t WHERE c.chave = t.carteira
            """, ct);

    public async Task<CarteiraRecuperada?> RecuperarAsync(string carteira, CancellationToken ct)
    {
        await ReconciliarExpiradasAsync(ct);
        var rows = await db.Database.SqlQuery<CarteiraRecuperada>($"""
            SELECT COALESCE((SELECT saldo FROM simulador_creditos_carteira WHERE chave = {carteira}), 0) AS "Saldo",
                   (SELECT id FROM simulador_creditos_pix WHERE carteira = {carteira}
                    ORDER BY criado DESC, id DESC LIMIT 1) AS "Pedido"
            WHERE EXISTS (SELECT 1 FROM simulador_creditos_carteira WHERE chave = {carteira})
               OR EXISTS (SELECT 1 FROM simulador_creditos_pix WHERE carteira = {carteira})
            """).ToListAsync(ct);
        return rows.SingleOrDefault();
    }

    public sealed record CarteiraRecuperada(int Saldo, Guid? Pedido);

    public async Task<PedidoPix?> PedidoAsync(Guid id, string carteira, bool criar, CancellationToken ct, int? pacote = null)
    {
        if (criar)
        {
            var ajustes = await painel.LerAsync(ct);
            if (pacote.HasValue && !await experience.Sessao(carteira,ct)) return null;
            var desconto=pacote.HasValue ? await experience.Percentual(carteira,ct) : 0;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO simulador_creditos_pix (id, carteira, valor, creditos, salao, pacote, beneficio_dias, desconto_cupom)
                SELECT {id},{carteira},coalesce(round(p.preco*(100-{desconto})/100,2),{ajustes.Preco}),coalesce(p.quantidade,{ajustes.Quantidade}),
                  s.id,p.codigo,CASE WHEN c.promocao AND coalesce(p.promocao,true) THEN c.dias END,coalesce(p.preco-round(p.preco*(100-{desconto})/100,2),0)
                FROM saas_saloes s LEFT JOIN experience_config c ON s.id=c.salao
                LEFT JOIN experience_pacote p ON p.salao=s.id AND p.codigo={pacote}
                WHERE s.id={experience.Salao} AND ({!pacote.HasValue} OR (p.ativo AND round(p.preco*(100-{desconto})/100,2)>=greatest(1,p.quantidade*{ajustes.CustoIa})))
                ON CONFLICT DO NOTHING
                """, ct);
        }

        var pedidos = await db.Database.SqlQuery<PedidoPix>($"""
            SELECT id AS "Id", valor AS "Valor", creditos AS "Creditos", pagamento AS "Pagamento",
                   liberado AS "Liberado",estado AS "Estado"
            FROM simulador_creditos_pix WHERE id = {id} AND carteira = {carteira} AND (salao IS NULL OR salao={experience.Salao})
            """).ToListAsync(ct);
        return pedidos.SingleOrDefault();
    }

    public Task<List<PedidoPix>> PedidosParaReconciliarAsync(CancellationToken ct) =>
        db.Database.SqlQuery<PedidoPix>($"""
            WITH lote AS (
                SELECT id FROM simulador_creditos_pix
                WHERE (salao IS NULL OR salao={experience.Salao}) AND NOT liberado AND pagamento IS NOT NULL AND reconciliar_em <= now()
                ORDER BY reconciliar_em
                LIMIT 10 FOR UPDATE SKIP LOCKED
            )
            UPDATE simulador_creditos_pix AS p
            SET reconciliar_em = now() + interval '5 minutes'
            FROM lote WHERE p.id = lote.id
            RETURNING p.id AS "Id", p.valor AS "Valor", p.creditos AS "Creditos",
                      p.pagamento AS "Pagamento", p.liberado AS "Liberado",p.estado AS "Estado"
            """).ToListAsync(ct);

    public async Task EncerrarReconciliacaoAsync(Guid pedido, CancellationToken ct) =>
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE simulador_creditos_pix SET reconciliar_em = 'infinity'::timestamptz WHERE id = {pedido}
            """, ct);

    public async Task RegistrarPagamentoAsync(Guid pedido, long pagamento, CancellationToken ct) =>
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE simulador_creditos_pix SET pagamento = {pagamento}
            WHERE id = {pedido} AND pagamento IS NULL
            """, ct);

    public async Task LiberarAsync(Guid pedido, long pagamento, CancellationToken ct)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            WITH liberacao AS (
                UPDATE simulador_creditos_pix SET liberado = true, estado='approved', restantes=creditos, expira_creditos=now()+interval '30 days',
                    validade=CASE WHEN beneficio_dias IS NOT NULL THEN now()+make_interval(days=>beneficio_dias) END
                WHERE id = {pedido} AND pagamento = {pagamento} AND liberado = false AND estorno=0
                RETURNING carteira, creditos
            )
            INSERT INTO simulador_creditos_carteira (chave, saldo)
            SELECT carteira, creditos FROM liberacao
            ON CONFLICT (chave) DO UPDATE SET saldo = simulador_creditos_carteira.saldo + EXCLUDED.saldo
            """, ct);
    }

    public async Task<bool> AutorizarConsulta(Guid id,CancellationToken ct) =>
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE simulador_creditos_pix SET consulta_em=now() WHERE id={id}
            AND (consulta_em IS NULL OR consulta_em<now()-interval '3 seconds')
            """,ct)==1;

    public async Task<PedidoPix?> PorPagamento(long pagamento,CancellationToken ct) =>
        (await db.Database.SqlQuery<PedidoPix>($"""
            SELECT id AS "Id",valor AS "Valor",creditos AS "Creditos",pagamento AS "Pagamento",liberado AS "Liberado",estado AS "Estado"
            FROM simulador_creditos_pix WHERE pagamento={pagamento} AND (salao IS NULL OR salao={experience.Salao})
            """).ToListAsync(ct)).SingleOrDefault();

    public async Task Atualizar(PedidoPix pedido,System.Text.Json.JsonElement json,CancellationToken ct)
    {
        var status=json.GetProperty("status").GetString();
        var estorno=status is "refunded" or "charged_back" ? pedido.Valor :
            json.TryGetProperty("transaction_amount_refunded",out var item) && item.ValueKind==System.Text.Json.JsonValueKind.Number
                && item.TryGetDecimal(out var parcial) ? parcial : 0m;
        if(estorno<0 || estorno>pedido.Valor) throw new InvalidDataException("Estorno inválido.");
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        if(status=="approved" && estorno<pedido.Valor) await LiberarAsync(pedido.Id,pedido.Pagamento!.Value,ct);
        if(estorno>0)
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                WITH alterado AS (
                    UPDATE simulador_creditos_pix SET estorno={estorno},estado={status},reconciliar_em='infinity'
                    WHERE id={pedido.Id} AND pagamento={pedido.Pagamento} AND estorno<{estorno}
                    RETURNING id,resgate,salao
                )
                INSERT INTO experience_evento(salao,autor,tipo,referencia,detalhe)
                SELECT coalesce(salao,{experience.Salao}),'Mercado Pago',
                  CASE WHEN resgate IS NULL THEN 'estorno' ELSE 'revisar resgate estornado' END,id,resgate::text FROM alterado
                """,ct);
        }
        if(status is "cancelled" or "rejected")
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE simulador_creditos_pix SET estado={status},reconciliar_em='infinity'
                WHERE id={pedido.Id} AND NOT liberado
                """,ct);
        await tx.CommitAsync(ct);
    }

    public sealed record PedidoPix(Guid Id, decimal Valor, int Creditos, long? Pagamento, bool Liberado, string Estado = "pending");
}
