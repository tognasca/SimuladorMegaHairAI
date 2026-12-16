using Microsoft.EntityFrameworkCore;
using SimuladorMegaHair.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SimuladorMegaHair.Api.Seguranca;
using SimuladorMegaHair.Infrastructure.Storage;

namespace SimuladorMegaHair.Api.Controllers;

/// <summary>
/// Entrega as fotos (originais e resultados) por URL assinada e com validade.
/// É anônimo de propósito: a assinatura HMAC na própria URL é a autorização
/// (a tag &lt;img&gt; não envia o cabeçalho X-Api-Key). Substitui o antigo
/// UseStaticFiles() sobre wwwroot inteiro, que expunha todas as fotos.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("media")]
public class MediaController : ControllerBase
{
    private readonly IWebHostEnvironment _env;
    private readonly MediaUrlSigner _signer;

    public MediaController(IWebHostEnvironment env, MediaUrlSigner signer)
    {
        _env = env;
        _signer = signer;
    }

    [HttpGet("{pasta}/{arquivo}")]
    public async Task<IActionResult> Obter([FromServices] AppDbContext db,string pasta, string arquivo, [FromQuery] long exp, [FromQuery] string? sig)
    {
        if (!CaminhosSeguros.TryNormalizar($"{pasta}/{arquivo}", out var p, out var a))
            return NotFound();

        if (!_signer.Validar(p, a, exp, sig))
            return StatusCode(StatusCodes.Status403Forbidden);

        var nome=CaminhosSeguros.Canonico(p,a);
        var bloqueado=await db.Database.SqlQuery<int>($"""
            SELECT 1 AS "Value" FROM "Simulacoes" s LEFT JOIN experience_resultado r ON r.simulacao=s."Id"
            WHERE s."FotoOriginalPath"={nome} OR s."FotoResultadoPath"={nome}
            HAVING bool_and(r.simulacao IS NOT NULL AND (r.excluido OR r.expira<=now()))
            """).AnyAsync(HttpContext.RequestAborted);
        if(bloqueado) return NotFound();
        var abs = Path.Combine(_env.ContentRootPath, "wwwroot", p, a);
        if (!System.IO.File.Exists(abs))
            return NotFound();

        Response.Headers.CacheControl = "private, no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return PhysicalFile(abs, TipoConteudo(a));
    }

    private static string TipoConteudo(string arquivo) =>
        Path.GetExtension(arquivo).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".webp" => "image/webp",
            _ => "image/jpeg"
        };
}
