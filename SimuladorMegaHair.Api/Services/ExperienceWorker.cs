using Microsoft.EntityFrameworkCore;
using SimuladorMegaHair.Infrastructure.Data;
using SimuladorMegaHair.Infrastructure.Storage;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SimuladorMegaHair.Api.Services;

public sealed class ExperienceWorker(IServiceScopeFactory scopes, IWebHostEnvironment env,
    IConfiguration config, IHttpClientFactory http, ILogger<ExperienceWorker> log) : BackgroundService
{
    public sealed record Evento(Guid Id,Guid Protocolo,string Tipo);
    public sealed record Arquivo(Guid Id,string Original,string Resultado);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var relogio=new PeriodicTimer(TimeSpan.FromMinutes(1));
        while(await relogio.WaitForNextTickAsync(ct))
        {
            try
            {
                await using var scope=scopes.CreateAsyncScope();
                var db=scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var salao=scope.ServiceProvider.GetRequiredService<ExperienceService>().Salao;
                await db.Database.ExecuteSqlRawAsync("DELETE FROM experience_recuperacao WHERE expira<=now()",ct);
                await Limpar(db,salao,env.ContentRootPath,ct);
                await Notificar(db,salao,ct);
            }
            catch(Exception e) when(!ct.IsCancellationRequested)
            {
                log.LogWarning("Manutenção Experience adiada ({Tipo})",e.GetType().Name);
            }
        }
    }

    public static async Task Limpar(AppDbContext db,Guid salao,string raiz,CancellationToken ct)
    {
        var arquivos=await db.Database.SqlQuery<Arquivo>($"""
            SELECT r.simulacao AS "Id",s."FotoOriginalPath" AS "Original",s."FotoResultadoPath" AS "Resultado"
            FROM experience_resultado r JOIN experience_sessao e USING(carteira)
            JOIN "Simulacoes" s ON s."Id"=r.simulacao
            WHERE e.salao={salao} AND NOT r.limpo AND (r.excluido OR r.expira<=now())
            ORDER BY r.expira LIMIT 50
            """).ToListAsync(ct);
        foreach(var item in arquivos)
        {
            foreach(var path in new[]{item.Original,item.Resultado})
            {
                if(!CaminhosSeguros.TryNormalizar(path,out var pasta,out var arquivo)) continue;
                var usado=await db.Database.SqlQuery<int>($"""
                    SELECT 1 AS "Value" FROM "Simulacoes" s LEFT JOIN experience_resultado r ON s."Id"=r.simulacao
                    WHERE (s."FotoOriginalPath"={path} OR s."FotoResultadoPath"={path})
                      AND (r.simulacao IS NULL OR (r.expira>now() AND NOT r.excluido))
                    UNION ALL SELECT 1 FROM "CatalogoItens" WHERE "FotoPath"={path}
                    """).AnyAsync(ct);
                if(usado) continue;
                try
                {
                    var local=CaminhosSeguros.ResolverExistente(raiz,path);
                    if((File.GetAttributes(local)&FileAttributes.ReparsePoint)==0) File.Delete(local);
                }
                catch(FileNotFoundException) { }
            }
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE experience_resultado SET limpo=true WHERE simulacao={item.Id}",ct);
        }
    }

    private async Task Notificar(AppDbContext db,Guid salao,CancellationToken ct)
    {
        var chave=config["Experience:ChaveEventos"];
        if(string.IsNullOrWhiteSpace(chave) || !Uri.TryCreate(config["Experience:DestinoEventos"],UriKind.Absolute,out var destino)
            || destino.Scheme!=Uri.UriSchemeHttps || !string.IsNullOrEmpty(destino.UserInfo)) return;
        var eventos=await db.Database.SqlQuery<Evento>($"""
            WITH fila AS (
                SELECT o.id FROM experience_outbox o JOIN experience_pedido p ON p.id=o.protocolo
                JOIN experience_resultado r USING(simulacao) JOIN experience_sessao s USING(carteira)
                WHERE s.salao={salao} AND o.enviado IS NULL AND o.proxima<=now()
                ORDER BY o.proxima LIMIT 10 FOR UPDATE OF o SKIP LOCKED
            )
            UPDATE experience_outbox o SET tentativas=tentativas+1,
                proxima=now()+make_interval(mins=>least(360,2<<least(tentativas,8)))
            FROM fila WHERE o.id=fila.id RETURNING o.id AS "Id",o.protocolo AS "Protocolo",o.tipo AS "Tipo"
            """).ToListAsync(ct);
        using var cliente=http.CreateClient("ExperienceEventos");
        foreach(var e in eventos)
        {
            var corpo=JsonSerializer.SerializeToUtf8Bytes(new {e.Id,e.Protocolo,e.Tipo,Salao=salao});
            using var req=new HttpRequestMessage(HttpMethod.Post,destino){Content=new ByteArrayContent(corpo)};
            req.Content.Headers.ContentType=new("application/json");
            req.Headers.Add("Idempotency-Key",e.Id.ToString());
            req.Headers.Add("X-Experience-Signature",Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(chave),corpo)));
            using var resposta=await cliente.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,ct);
            if(resposta.IsSuccessStatusCode)
                await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE experience_outbox SET enviado=now() WHERE id={e.Id}",ct);
        }
    }
}
