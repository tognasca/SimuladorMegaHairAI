using Microsoft.EntityFrameworkCore;
using SimuladorMegaHair.Domain.DTOs;
using SimuladorMegaHair.Infrastructure.Data;

namespace SimuladorMegaHair.Api.Services;

// O salão é definido pelo servidor da instalação, nunca pelo navegador.
public sealed class ExperienceService(AppDbContext db, IConfiguration config)
{
    public Guid Salao { get; } = config.GetValue("Experience:SalaoId", Guid.Parse("11111111-1111-4111-8111-111111111111"));

    public IntegracoesExperience Integracoes() => new(
        !string.IsNullOrWhiteSpace(config["MercadoPago:AccessToken"]) && config.GetValue<bool>("Creditos:Ativo"),
        !string.IsNullOrWhiteSpace(config["MercadoPago:WebhookSecret"]) && !string.IsNullOrWhiteSpace(config["MercadoPago:CollectorId"]),
        !string.IsNullOrWhiteSpace(config["Experience:DestinoEventos"]) && !string.IsNullOrWhiteSpace(config["Experience:ChaveEventos"]),
        config.GetValue<bool>("MegaHairPro:ConsultarPreco"), !string.IsNullOrWhiteSpace(config["OpenAI:ApiToken"]),
        config.GetValue<int>("Experience:LimiteProfissional"),config.GetValue<int>("Experience:LimiteSalao"),
        config.GetValue<decimal>("Experience:TetoDiario"),Math.Clamp(config.GetValue<decimal>("Experience:TaxaPercentual"),0,99),
        Math.Clamp(config.GetValue<decimal>("Experience:MargemMinima"),0,99));

    public decimal PrecoMinimo(decimal custo)
    {
        var regras=Integracoes();
        var liquido=100-regras.Margem-regras.Taxa;
        return liquido<=0 ? 10001m : Math.Max(1m,decimal.Ceiling(custo*10000/liquido)/100);
    }

    public async Task<bool> AutorizarGeracao(string? profissional,decimal custo,CancellationToken ct)
    {
        var regras=Integracoes();
        if(regras.PorProfissional<=0 && regras.PorSalao<=0 && regras.TetoDiario<=0) return true;
        if(regras.TetoDiario>0 && custo<=0) return false;
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({Salao}::text, 47))",ct);
        var autor=profissional??"publico";
        var n=await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO experience_evento(salao,autor,tipo,detalhe)
            SELECT {Salao},{autor},'tentativa IA',{custo}::text
            FROM experience_evento WHERE salao={Salao} AND tipo='tentativa IA'
              AND instante>=date_trunc('day',now(),'America/Sao_Paulo')
            HAVING ({regras.PorSalao}<=0 OR count(*)<{regras.PorSalao})
              AND ({profissional==null} OR {regras.PorProfissional}<=0 OR count(*) FILTER(WHERE autor={autor})<{regras.PorProfissional})
              AND ({regras.TetoDiario}<=0 OR coalesce(sum(detalhe::numeric),0)+{custo}<={regras.TetoDiario})
            """,ct);
        await tx.CommitAsync(ct);
        return n==1;
    }

    public async Task<RegrasExperience> Regras(CancellationToken ct) =>
        (await db.Database.SqlQuery<RegrasExperience>($"""
            SELECT automatico AS "EnviarOrcamentoAutomaticamente", promocao AS "Promocao",
                   dias AS "Dias", horas AS "Horas" FROM experience_config WHERE salao={Salao}
            """).ToListAsync(ct)).SingleOrDefault() ?? new();

    public Task<List<PacoteExperience>> Pacotes(CancellationToken ct) =>
        db.Database.SqlQuery<PacoteExperience>($"""
            SELECT codigo AS "Codigo",nome AS "Nome",preco AS "Preco",quantidade AS "Quantidade",
                ativo AS "Ativo",promocao AS "Promocao" FROM experience_pacote WHERE salao={Salao} ORDER BY codigo
            """).ToListAsync(ct);

    public async Task<int> Percentual(string? carteira,CancellationToken ct) =>
        (await db.Database.SqlQuery<int>($"""
            SELECT l.percentual AS "Value" FROM experience_sessao s JOIN experience_link l ON l.token=s.convite
            WHERE s.carteira={carteira} AND s.salao={Salao} AND NOT l.revogado AND l.expira>now()
            """).ToListAsync(ct)).SingleOrDefault();

    public static decimal Preco(decimal valor,int percentual) =>
        decimal.Round(valor*(100-percentual)/100m,2,MidpointRounding.AwayFromZero);

    public async Task<bool> Sessao(string? carteira, CancellationToken ct) =>
        carteira != null && await db.Database.SqlQuery<int>($"""
            SELECT 1 AS "Value" FROM experience_sessao WHERE carteira={carteira} AND salao={Salao}
            """).AnyAsync(ct);

    public async Task Publicar(SimulacaoResponse resposta, string? carteira, decimal? valor, CancellationToken ct)
    {
        var regras = await Regras(ct);
        if (!regras.EnviarOrcamentoAutomaticamente || valor is not > 0)
        {
            resposta.ValorEstimado = 0;
            resposta.PrecoMegaHairProIndisponivel = true;
            resposta.OrcamentoManual = !regras.EnviarOrcamentoAutomaticamente;
        }
        if (!await Sessao(carteira, ct)) return;
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO experience_resultado(simulacao,carteira,valor,expira)
            VALUES({resposta.Id},{carteira},{valor},now()+make_interval(hours=>{regras.Horas}))
            ON CONFLICT DO NOTHING
            """,ct);
    }

    public Task Evento(string autor,string tipo,Guid? id,string? detalhe,CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO experience_evento(salao,autor,tipo,referencia,detalhe)
            VALUES({Salao},{autor},{tipo},{id},{detalhe})
            """,ct);

    public static string? Telefone(string? entrada)
    {
        if (entrada is null || entrada.Length > 25 || entrada.Any(c => !char.IsAsciiDigit(c) && !" ()+-".Contains(c))) return null;
        var numero = new string(entrada.Where(char.IsAsciiDigit).ToArray());
        if (numero.Length is 12 or 13 && numero.StartsWith("55")) numero = numero[2..];
        return numero.Length is 10 or 11 && numero[0]!='0' && numero[1]!='0' ? "55"+numero : null;
    }
}
