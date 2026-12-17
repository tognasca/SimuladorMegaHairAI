using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using SimuladorMegaHair.Api.Seguranca;
using SimuladorMegaHair.Api.Services;
using SimuladorMegaHair.Domain.DTOs;
using SimuladorMegaHair.Infrastructure.Data;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;

namespace SimuladorMegaHair.Api.Controllers;

[ApiController, Route("api/experience"), ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
[EnableRateLimiting("Experience")]
public sealed class ExperienceController(AppDbContext db, ExperienceService app, IConfiguration config,
    MediaUrlSigner signer, PainelPiloto painel) : ControllerBase
{
    private string? Carteira => CreditosSimulacao.Carteira(Request.Headers["X-Simulador-Carteira"].ToString());
    private string? Email => User.FindFirstValue(ClaimTypes.Email) ?? User.FindFirstValue("email");
    private bool Admin => User.Identity?.IsAuthenticated == true && !string.IsNullOrWhiteSpace(Email)
        && string.Equals(Email,config["Piloto:OperadorEmail"]?.Trim(),StringComparison.OrdinalIgnoreCase);

    [HttpGet("regras")]
    public async Task<IActionResult> Regras(CancellationToken ct) => Ok(await app.Regras(ct));

    [Authorize,HttpPut("regras")]
    public async Task<IActionResult> Salvar(RegrasExperience regras,CancellationToken ct)
    {
        if(!Admin) return Forbid();
        if(regras.Dias is <1 or >365 || regras.Horas is <1 or >720) return BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO experience_config(salao) VALUES({app.Salao}) ON CONFLICT DO NOTHING",ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM experience_config WHERE salao={app.Salao} FOR UPDATE",ct);
        var anterior=await app.Regras(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE experience_config SET automatico={regras.EnviarOrcamentoAutomaticamente},promocao={regras.Promocao},
                dias={regras.Dias},horas={regras.Horas} WHERE salao={app.Salao}
            """,ct);
        await app.Evento(Email!,"configuracao",null,JsonSerializer.Serialize(new { anterior,regras }),ct);
        await tx.CommitAsync(ct);
        return NoContent();
    }

    [HttpGet("pacotes")]
    public async Task<IActionResult> Pacotes(CancellationToken ct)
    {
        var pacotes=await app.Pacotes(ct);
        if(Admin) return Ok(pacotes);
        var percentual=await app.Percentual(Carteira,ct);
        var custo=(await painel.LerAsync(ct)).CustoIa;
        foreach(var p in pacotes) p.Preco=ExperienceService.Preco(p.Preco,percentual);
        return Ok(pacotes.Where(p=>p.Ativo && p.Preco>=app.PrecoMinimo(p.Quantidade*custo)));
    }

    [Authorize,HttpPut("pacotes")]
    public async Task<IActionResult> SalvarPacote(PacoteExperience p,CancellationToken ct)
    {
        if(!Admin) return Forbid();
        if(string.IsNullOrWhiteSpace(p.Nome) || p.Nome.Length>60 || p.Codigo is <1 or >100 ||
           p.Quantidade is <1 or >50 || p.Preco is <1 or >10000 || decimal.Round(p.Preco,2)!=p.Preco ||
           p.Preco < app.PrecoMinimo((await painel.LerAsync(ct)).CustoIa*p.Quantidade)) return BadRequest();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO experience_pacote(salao,codigo,nome,preco,quantidade,ativo,promocao)
            VALUES({app.Salao},{p.Codigo},{p.Nome.Trim()},{p.Preco},{p.Quantidade},{p.Ativo},{p.Promocao})
            ON CONFLICT(salao,codigo) DO UPDATE SET nome=excluded.nome,preco=excluded.preco,
                quantidade=excluded.quantidade,ativo=excluded.ativo,promocao=excluded.promocao
            """,ct);
        return NoContent();
    }

    [Authorize,HttpPost("links")]
    public async Task<IActionResult> CriarLink(LinkExperience link,CancellationToken ct)
    {
        if(!Admin) return Forbid();
        if(link.Bonus is <0 or >50 || link.Percentual is <0 or >90 || link.Dias is <1 or >365 || link.Limite is <1 or >100000 || string.IsNullOrWhiteSpace(link.Origem)
            || link.Origem.Length>80) return BadRequest();
        var token=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO experience_link(token,salao,origem,expira,limite,bonus,percentual,responsavel)
            VALUES({token},{app.Salao},{link.Origem.Trim()},now()+make_interval(days=>{link.Dias}),{link.Limite},{link.Bonus},{link.Percentual},{Email})
            """,ct);
        return NoContent();
    }

    [Authorize,HttpGet("links")]
    public async Task<IActionResult> Links(CancellationToken ct)
    {
        if(!Admin) return Forbid();
        return Ok(await db.Database.SqlQuery<Convite>($"""
            SELECT token AS "Token",origem AS "Origem",expira AS "Expira",limite AS "Limite",usos AS "Usos",revogado AS "Revogado",bonus AS "Bonus",percentual AS "Percentual"
            FROM experience_link WHERE salao={app.Salao} ORDER BY expira DESC LIMIT 100
            """).ToListAsync(ct));
    }

    [Authorize,HttpDelete("links/{token}")]
    public async Task<IActionResult> Revogar(string token,CancellationToken ct)
    {
        if(!Admin) return Forbid();
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE experience_link SET revogado=true WHERE salao={app.Salao} AND token={token}",ct);
        return NoContent();
    }

    [HttpPost("entrada")]
    public async Task<IActionResult> Entrar(EntradaExperience dados,CancellationToken ct)
    {
        var telefone=ExperienceService.Telefone(dados.Whatsapp);
        var origem=dados.Origem;
        if(Carteira is null || !dados.Aceite || telefone is null || string.IsNullOrWhiteSpace(dados.Nome) ||
           dados.Nome.Length>60 || string.IsNullOrWhiteSpace(origem)) return BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        string? convite=null;
        if(origem is not ("direto" or "instagram" or "whatsapp"))
        {
            convite=origem;
            var links=await db.Database.SqlQuery<string>($"""
                UPDATE experience_link SET usos=usos+1 WHERE salao={app.Salao} AND token={origem}
                AND NOT revogado AND expira>now() AND usos<limite RETURNING origem AS "Value"
                """).ToListAsync(ct);
            if(links.Count==0) return StatusCode(410);
            origem=links.Single();
        }
        var rows=await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO experience_sessao(carteira,salao,nome,whatsapp,origem,convite)
            VALUES({Carteira},{app.Salao},{dados.Nome.Trim()},{telefone},{origem},{convite}) ON CONFLICT DO NOTHING
            """,ct);
        if(rows!=1) return Conflict();
        if(convite!=null)
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO simulador_creditos_carteira(chave,saldo)
                SELECT {Carteira},bonus FROM experience_link WHERE token={convite} AND bonus>0
                ON CONFLICT(chave) DO UPDATE SET saldo=simulador_creditos_carteira.saldo+excluded.saldo
                """,ct);
        await tx.CommitAsync(ct);
        return NoContent();
    }

    private IDataProtector Protetor => HttpContext.RequestServices.GetRequiredService<IDataProtectionProvider>()
        .CreateProtector("experience.recuperacao.v1",app.Salao.ToString());

    private static string Hash(string codigo)=>Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(codigo)));

    [HttpPost("codigo")]
    public async Task<IActionResult> CriarCodigo(CancellationToken ct)
    {
        if(!await app.Sessao(Carteira,ct)) return NotFound();
        var codigo=Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        var protegido=Protetor.Protect(Request.Headers["X-Simulador-Carteira"].ToString());
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO experience_recuperacao(carteira,codigo,conteudo,expira)
            VALUES({Carteira},{Hash(codigo)},{protegido},now()+interval '10 minutes')
            ON CONFLICT(carteira) DO UPDATE SET codigo=excluded.codigo,conteudo=excluded.conteudo,expira=excluded.expira
            """,ct);
        return Ok(new CodigoTemporario(codigo));
    }

    [HttpPost("recuperar")]
    public async Task<IActionResult> Recuperar(CodigoTemporario dados,CancellationToken ct)
    {
        var codigo=dados.Codigo?.Trim().ToUpperInvariant();
        if(codigo?.Length!=32 || !codigo.All(char.IsAsciiHexDigit)) return BadRequest();
        var linhas=await db.Database.SqlQuery<string>($"""
            DELETE FROM experience_recuperacao r USING experience_sessao s
            WHERE r.carteira=s.carteira AND s.salao={app.Salao} AND r.codigo={Hash(codigo)} AND r.expira>now()
            RETURNING r.conteudo AS "Value"
            """).ToListAsync(ct);
        if(linhas.Count!=1) return NotFound();
        try { return Ok(new CodigoTemporario(Protetor.Unprotect(linhas.Single()))); }
        catch(CryptographicException) { return NotFound(); }
    }

    [HttpGet("conta")]
    public async Task<IActionResult> Conta(CancellationToken ct)
    {
        var contas=await db.Database.SqlQuery<ContaExperience>($"""
            SELECT s.nome AS "Nome",s.whatsapp AS "Whatsapp",coalesce(c.saldo,0) AS "Saldo",coalesce(b.valor-b.estorno,0) AS "Beneficio",b.validade AS "Validade"
            FROM experience_sessao s LEFT JOIN simulador_creditos_carteira c ON c.chave=s.carteira
            LEFT JOIN LATERAL (SELECT * FROM simulador_creditos_pix p WHERE p.salao=s.salao AND p.carteira=s.carteira
                AND p.liberado AND p.validade>now() AND p.resgate IS NULL AND p.estorno<p.valor ORDER BY validade LIMIT 1) b ON true
            WHERE s.carteira={Carteira} AND s.salao={app.Salao}
            """).ToListAsync(ct);
        return contas.Count==0 ? NotFound() : Ok(contas.Single());
    }

    [HttpGet("historico")]
    public async Task<IActionResult> Historico(CancellationToken ct) =>
        Ok(await db.Database.SqlQuery<VisualExperience>($"""
            SELECT r.simulacao AS "Id",r.expira AS "Expira",p.id AS "Protocolo",
                CASE WHEN p.enviado IS NOT NULL THEN p.valor END AS "Valor",coalesce(p.agenda,false) AS "Agenda"
            FROM experience_resultado r JOIN experience_sessao s USING(carteira)
            LEFT JOIN experience_pedido p ON p.simulacao=r.simulacao
            WHERE s.salao={app.Salao} AND s.carteira={Carteira} AND r.expira>now() AND NOT r.excluido
            ORDER BY r.expira DESC LIMIT 100
            """).ToListAsync(ct));

    [HttpGet("visual/{id:guid}")]
    public async Task<IActionResult> Visual(Guid id,CancellationToken ct)
    {
        var permitido=await db.Database.SqlQuery<int>($"""
            SELECT 1 AS "Value" FROM experience_resultado r JOIN experience_sessao s USING(carteira)
            WHERE r.simulacao={id} AND s.salao={app.Salao} AND NOT r.excluido AND r.expira>now()
              AND (s.carteira={Carteira} OR ({Admin} AND EXISTS(SELECT 1 FROM experience_pedido p WHERE p.simulacao=r.simulacao)))
            """).AnyAsync(ct);
        if(!permitido) return NotFound();
        var sim=await db.Simulacoes.FindAsync(new object[]{id},ct);
        if(sim is null) return NotFound();
        var resp=SimulacoesController.MontarResponse(sim,$"{Request.Scheme}://{Request.Host}",signer,true);
        resp.ValorEstimado=0;
        resp.PrecoMegaHairProIndisponivel=true;
        return Ok(resp);
    }

    [HttpDelete("visual/{id:guid}")]
    public async Task<IActionResult> Excluir(Guid id,CancellationToken ct)
    {
        if(!await app.Sessao(Carteira,ct)) return NotFound();
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE experience_resultado SET excluido=true WHERE simulacao={id} AND carteira={Carteira}",ct);
        return NoContent();
    }

    [HttpPost("pedido/{id:guid}")]
    public async Task<IActionResult> Pedir(Guid id,Compartilhar dados,CancellationToken ct)
    {
        if(!dados.Autorizado || !await app.Sessao(Carteira,ct)) return BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO experience_config(salao) VALUES({app.Salao}) ON CONFLICT DO NOTHING",ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM experience_config WHERE salao={app.Salao} FOR SHARE",ct);
        var protocolo=Guid.NewGuid();
        var novo=await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO experience_pedido(id,simulacao,valor,manual,enviado)
            SELECT {protocolo},r.simulacao,nullif(r.valor,0),NOT c.automatico,
              CASE WHEN c.automatico AND r.valor>0 THEN now() END
            FROM experience_resultado r JOIN experience_config c ON c.salao={app.Salao}
            WHERE r.simulacao={id} AND r.carteira={Carteira} AND NOT r.excluido AND r.expira>now()
            ON CONFLICT(simulacao) DO NOTHING
            """,ct);
        if(novo==1)
        {
            await app.Evento("cliente","compartilhamento autorizado",protocolo,"2027-1",ct);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO experience_outbox(id,protocolo,tipo) VALUES({Guid.NewGuid()},{protocolo},'orcamento solicitado')
                """,ct);
        }
        var item=await db.Database.SqlQuery<Guid>($"""
            SELECT p.id AS "Value" FROM experience_pedido p JOIN experience_resultado r USING(simulacao)
            WHERE r.simulacao={id} AND r.carteira={Carteira} AND NOT r.excluido AND r.expira>now()
            """).SingleOrDefaultAsync(ct);
        if(item==Guid.Empty) return NotFound();
        await tx.CommitAsync(ct);
        return Ok(item);
    }

    [HttpPost("agenda/{id:guid}")]
    public async Task<IActionResult> Agendar(Guid id,CancellationToken ct)
    {
        var n=await db.Database.ExecuteSqlInterpolatedAsync($"""
            WITH pedido AS (
                UPDATE experience_pedido p SET agenda=true FROM experience_resultado r JOIN experience_sessao s USING(carteira)
                WHERE p.simulacao=r.simulacao AND p.id={id} AND s.salao={app.Salao} AND r.carteira={Carteira}
                    AND NOT r.excluido AND r.expira>now() RETURNING p.id
            )
            INSERT INTO experience_outbox(id,protocolo,tipo) SELECT {Guid.NewGuid()},id,'agendamento solicitado' FROM pedido
            ON CONFLICT(protocolo,tipo) DO UPDATE SET tipo=excluded.tipo
            """,ct);
        return n==1 ? NoContent() : NotFound();
    }

    [Authorize,HttpGet("integracoes")]
    public IActionResult Integracoes() => Admin ? Ok(app.Integracoes()) : Forbid();

    [Authorize,HttpGet("campanhas")]
    public async Task<IActionResult> Campanhas(CancellationToken ct)
    {
        if(!Admin) return Forbid();
        return Ok(await db.Database.SqlQuery<ResumoCampanha>($"""
            WITH pagamentos AS (
                SELECT carteira,count(*) AS pacotes,sum(valor-estorno) AS receita
                FROM simulador_creditos_pix WHERE salao={app.Salao} AND liberado GROUP BY carteira
            ), vendas AS (
                SELECT r.carteira,count(*) AS simulacoes,count(p.id) AS pedidos,count(p.enviado) AS enviados,
                    count(*) FILTER(WHERE p.agenda) AS agendas,count(p.contratado) AS contratos,
                    sum(p.valor-p.desconto) FILTER(WHERE p.contratado IS NOT NULL) AS servicos,sum(p.desconto) AS descontos
                FROM experience_resultado r LEFT JOIN experience_pedido p USING(simulacao) GROUP BY r.carteira
            )
            SELECT origem AS "Origem",count(*) AS "Clientes",coalesce(sum(pacotes),0)::bigint AS "Pacotes",
                coalesce(sum(receita),0) AS "ReceitaPix",coalesce(sum(simulacoes),0)::bigint AS "Simulacoes",
                coalesce(sum(pedidos),0)::bigint AS "Orcamentos",coalesce(sum(enviados),0)::bigint AS "Enviados",
                coalesce(sum(agendas),0)::bigint AS "Agendas",coalesce(sum(contratos),0)::bigint AS "Contratos",
                coalesce(sum(servicos),0) AS "Servicos",coalesce(sum(descontos),0) AS "Descontos"
            FROM experience_sessao s LEFT JOIN pagamentos USING(carteira) LEFT JOIN vendas USING(carteira)
            WHERE s.salao={app.Salao} GROUP BY origem ORDER BY count(*) DESC
            """).ToListAsync(ct));
    }

    [Authorize,HttpGet("atendimentos")]
    public async Task<IActionResult> Atendimentos(CancellationToken ct)
    {
        if(!Admin) return Forbid();
        return Ok(await db.Database.SqlQuery<Atendimento>($"""
            SELECT p.id AS "Id",p.simulacao AS "Simulacao",s.nome AS "Nome",s.whatsapp AS "Whatsapp",s.origem AS "Origem",
                p.solicitado AS "Solicitado",p.enviado AS "Enviado",p.valor AS "Valor",p.agenda AS "Agenda",
                p.contratado AS "Contratado",p.desconto AS "Desconto",coalesce(b.valor-b.estorno,0) AS "Beneficio",
                b.validade AS "Validade",p.manual AS "Manual",
                p.etapa AS "Etapa",p.notas AS "Notas",p.responsavel AS "Responsavel",p.proxima AS "Proxima"
            FROM experience_pedido p JOIN experience_resultado r USING(simulacao) JOIN experience_sessao s USING(carteira)
            LEFT JOIN LATERAL (SELECT * FROM simulador_creditos_pix x WHERE x.salao=s.salao AND x.carteira=s.carteira
                AND x.liberado AND x.validade>now() AND x.resgate IS NULL AND x.estorno<x.valor ORDER BY validade LIMIT 1) b ON true
            WHERE s.salao={app.Salao} ORDER BY p.solicitado DESC LIMIT 200
            """).ToListAsync(ct));
    }

    [Authorize,HttpPut("andamento/{id:guid}")]
    public async Task<IActionResult> Andamento(Guid id,Evolucao dados,CancellationToken ct)
    {
        if(!Admin) return Forbid();
        if(dados.Notas?.Length>1000 || dados.Etapa is not ("Em contato" or "Agendamento confirmado" or "Serviço realizado" or "Perdido"))
            return BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        var n=await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE experience_pedido p SET etapa={dados.Etapa},notas={dados.Notas},proxima={dados.Proxima?.ToUniversalTime()},responsavel={Email}
            FROM experience_resultado r JOIN experience_sessao s USING(carteira)
            WHERE p.simulacao=r.simulacao AND p.id={id} AND s.salao={app.Salao}
            """,ct);
        if(n!=1) return NotFound();
        await app.Evento(Email!,"andamento",id,dados.Etapa,ct);
        await tx.CommitAsync(ct);
        return NoContent();
    }

    [Authorize,HttpPost("enviar/{id:guid}")]
    public async Task<IActionResult> Enviar(Guid id,Decisao dados,CancellationToken ct)
    {
        if(!Admin) return Forbid();
        if(dados.Valor is not (>0 and <=9999999) || decimal.Round(dados.Valor.Value,2)!=dados.Valor) return BadRequest();
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        var n=await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE experience_pedido p SET enviado=now(),valor={dados.Valor},manual=true
            FROM experience_resultado r JOIN experience_sessao s USING(carteira)
            WHERE p.simulacao=r.simulacao AND p.id={id} AND s.salao={app.Salao} AND p.enviado IS NULL
                AND NOT r.excluido AND r.expira>now()
            """,ct);
        if(n!=1) return Conflict();
        await app.Evento(Email!,"envio manual no histórico",id,null,ct);
        await tx.CommitAsync(ct);
        return NoContent();
    }

    [Authorize,HttpPost("contratar/{id:guid}")]
    public async Task<IActionResult> Contratar(Guid id,Decisao dados,CancellationToken ct)
    {
        if(!Admin) return Forbid();
        await using var tx=await db.Database.BeginTransactionAsync(ct);
        var n=await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE experience_pedido p SET contratado=now(),desconto=0
            FROM experience_resultado r JOIN experience_sessao s USING(carteira)
            WHERE p.simulacao=r.simulacao AND p.id={id} AND s.salao={app.Salao} AND p.enviado IS NOT NULL
                AND p.valor={dados.Valor} AND p.contratado IS NULL
            """,ct);
        if(n!=1) return Conflict();
        if(dados.AplicarCredito)
        {
            var aplicado=await db.Database.ExecuteSqlInterpolatedAsync($"""
                WITH escolhido AS (
                    SELECT x.id FROM simulador_creditos_pix x JOIN experience_resultado r USING(carteira)
                    JOIN experience_pedido p ON r.simulacao=p.simulacao WHERE p.id={id} AND x.salao={app.Salao}
                    AND x.liberado AND x.validade>now() AND x.resgate IS NULL AND x.estorno<x.valor
                    ORDER BY x.validade LIMIT 1 FOR UPDATE OF x
                ), uso AS (
                    UPDATE simulador_creditos_pix x SET resgate={id} FROM escolhido e WHERE x.id=e.id AND x.resgate IS NULL
                    RETURNING x.valor-x.estorno AS credito
                )
                UPDATE experience_pedido p SET desconto=least(p.valor,uso.credito) FROM uso WHERE p.id={id}
                """,ct);
            if(aplicado!=1) return Conflict();
        }
        await app.Evento(Email!,"contratacao",id,dados.AplicarCredito?"com resgate":"sem resgate",ct);
        await tx.CommitAsync(ct);
        return NoContent();
    }
}
