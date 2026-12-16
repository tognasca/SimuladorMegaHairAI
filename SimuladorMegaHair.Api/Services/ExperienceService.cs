using Microsoft.EntityFrameworkCore;
using SimuladorMegaHair.Domain.DTOs;
using SimuladorMegaHair.Infrastructure.Data;

namespace SimuladorMegaHair.Api.Services;

// O salão é definido pelo servidor da instalação, nunca pelo navegador.
public sealed class ExperienceService(AppDbContext db, IConfiguration config)
{
    public Guid Salao { get; } = config.GetValue("Experience:SalaoId", Guid.Parse("11111111-1111-4111-8111-111111111111"));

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
