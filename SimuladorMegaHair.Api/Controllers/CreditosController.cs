using Microsoft.AspNetCore.RateLimiting;
using System.ComponentModel.DataAnnotations;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SimuladorMegaHair.Api.Services;

namespace SimuladorMegaHair.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/creditos")]
public sealed class CreditosController(
    CreditosSimulacao creditos, IHttpClientFactory clientes, IConfiguration config, PainelPiloto painel, ExperienceService experience) : ControllerBase
{
    [HttpGet("oferta")]
    public async Task<IActionResult> Oferta(CancellationToken ct)
    {
        var ajustes = await painel.LerAsync(ct);
        return Ok(new
        {
            ativo = creditos.Ativo && ajustes.PublicoAtivo && !string.IsNullOrWhiteSpace(Token),
            preco = ajustes.Preco,
            quantidade = ajustes.Quantidade
        });
    }

    private string? Token => config["MercadoPago:AccessToken"];

    [HttpGet("carteira")]
    [EnableRateLimiting("PixConsulta")]
    public async Task<IActionResult> Recuperar(CancellationToken ct)
    {
        var carteira = CreditosSimulacao.Carteira(Request.Headers["X-Simulador-Carteira"].ToString());
        if (carteira is null) return BadRequest();
        var estado = await creditos.RecuperarAsync(carteira, ct);
        Response.Headers.CacheControl = "no-store";
        return estado is null ? NotFound() : Ok(estado);
    }

    public sealed record DadosPix(
        Guid PedidoId, decimal PrecoConfirmado, int QuantidadeConfirmada,
        [EmailAddress, Required, MaxLength(254)] string Email,
        [RegularExpression("^[0-9]{11}$"), Required] string Cpf, int? Pacote = null);

    [HttpPost("pix")]
    [EnableRateLimiting("PixEscrita")]
    public async Task<IActionResult> CriarPix(DadosPix dados, CancellationToken ct)
    {
        if (!creditos.Ativo || !(await painel.LerAsync(ct)).PublicoAtivo || string.IsNullOrWhiteSpace(Token))
            return StatusCode(503);
        var carteira = CreditosSimulacao.Carteira(Request.Headers["X-Simulador-Carteira"].ToString());
        if (carteira is null || dados.PedidoId == Guid.Empty) return BadRequest();
        var pedido = await creditos.PedidoAsync(dados.PedidoId, carteira, criar: false, ct);
        var oferta = await painel.LerAsync(ct);
        var pacote = dados.Pacote.HasValue ? (await experience.Pacotes(ct)).SingleOrDefault(p=>p.Codigo==dados.Pacote && p.Ativo) : null;
        if(pedido is null && dados.Pacote.HasValue && pacote is null) return Conflict();
        var preco = pedido?.Valor ?? (pacote is null ? oferta.Preco :
            ExperienceService.Preco(pacote.Preco,await experience.Percentual(carteira,ct)));
        var quantidade = pedido?.Creditos ?? pacote?.Quantidade ?? oferta.Quantidade;
        if(pedido==null && preco<experience.PrecoMinimo(oferta.CustoIa*quantidade)) return Conflict(new {preco,quantidade});
        if (preco != dados.PrecoConfirmado || quantidade != dados.QuantidadeConfirmada)
            return Conflict(new { preco, quantidade });
        pedido ??= await creditos.PedidoAsync(dados.PedidoId, carteira, criar: true, ct, dados.Pacote);
        if (pedido is null) return NotFound();
        if (pedido.Valor != dados.PrecoConfirmado || pedido.Creditos != dados.QuantidadeConfirmada)
            return Conflict(new { preco = pedido.Valor, quantidade = pedido.Creditos });
        if (pedido.Pagamento.HasValue) return await Consultar(pedido, ct);

        using var req = new HttpRequestMessage(HttpMethod.Post, "v1/payments")
        {
            Content = JsonContent.Create(new
            {
                transaction_amount = pedido.Valor,
                payment_method_id = "pix",
                external_reference = pedido.Id.ToString("N"),
                description = $"{config["Creditos:NomeNoPix"] ?? "Simulador Mega Hair"} - {pedido.Creditos} simulações",
                payer = new { email = dados.Email, identification = new { type = "CPF", number = dados.Cpf } }
            })
        };
        req.Headers.Add("X-Idempotency-Key", pedido.Id.ToString());
        using var resposta = await EnviarAsync(req, ct);
        if (resposta is null || !resposta.IsSuccessStatusCode) return StatusCode(502);
        using var json = await resposta.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken: ct);
        if (json is null || !json.RootElement.TryGetProperty("id", out var id) || !id.TryGetInt64(out var pagamento))
            return StatusCode(502);
        var vinculado = pedido with { Pagamento = pagamento };
        if (!PixReconciliacao.Confere(vinculado, json.RootElement,config["MercadoPago:CollectorId"])) return StatusCode(502);
        await creditos.RegistrarPagamentoAsync(pedido.Id, pagamento, ct);
        return await Responder(vinculado, json.RootElement, ct);
    }

    [HttpPost("webhook")]
    public async Task<IActionResult> Webhook(CancellationToken ct)
    {
        var id=Request.Query["data.id"].ToString();
        if(!NotificacaoPix.Valida(config["MercadoPago:WebhookSecret"],Request.Headers["x-signature"].ToString(),
            Request.Headers["x-request-id"].ToString(),id,DateTimeOffset.UtcNow.ToUnixTimeSeconds())) return Unauthorized();
        if(string.IsNullOrWhiteSpace(Token) || string.IsNullOrWhiteSpace(config["MercadoPago:CollectorId"])) return StatusCode(503);
        var pedido=await creditos.PorPagamento(long.Parse(id),ct);
        if(pedido is null) return Ok();
        using var req=new HttpRequestMessage(HttpMethod.Get,$"v1/payments/{id}");
        using var resp=await EnviarAsync(req,ct);
        if(resp is null || !resp.IsSuccessStatusCode) return StatusCode(502);
        using var json=await resp.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken:ct);
        if(json is null || !PixReconciliacao.Confere(pedido,json.RootElement,config["MercadoPago:CollectorId"])) return StatusCode(502);
        await creditos.Atualizar(pedido,json.RootElement,ct);
        return Ok();
    }

    [HttpGet("pix/{id:guid}")]
    [EnableRateLimiting("PixConsulta")]
    public async Task<IActionResult> StatusPix(Guid id, CancellationToken ct, [FromQuery] bool local = false)
    {
        if (!creditos.Ativo || string.IsNullOrWhiteSpace(Token)) return StatusCode(503);
        var carteira = CreditosSimulacao.Carteira(Request.Headers["X-Simulador-Carteira"].ToString());
        if (carteira is null) return BadRequest();
        var pedido = await creditos.PedidoAsync(id, carteira, criar: false, ct);
        if (pedido?.Pagamento is null) return NotFound();
        Response.Headers.CacheControl = "no-store";
        if (pedido.Estado is "refunded" or "charged_back" or "cancelled" or "rejected")
            return Ok(new {status=pedido.Estado});
        if (local && !pedido.Liberado) return NoContent();
        return await Consultar(pedido, ct);
    }

    private async Task<IActionResult> Consultar(CreditosSimulacao.PedidoPix pedido, CancellationToken ct)
    {
        if (pedido.Estado is "refunded" or "charged_back" or "cancelled" or "rejected")
            return Ok(new {status=pedido.Estado});
        if (pedido.Liberado) return Ok(new { status = "approved", preco = pedido.Valor, quantidade = pedido.Creditos });
        if (!await creditos.AutorizarConsulta(pedido.Id,ct)) return NoContent();
        using var req = new HttpRequestMessage(HttpMethod.Get, $"v1/payments/{pedido.Pagamento}");
        using var resposta = await EnviarAsync(req, ct);
        if (resposta is null || !resposta.IsSuccessStatusCode) return StatusCode(502);
        using var json = await resposta.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken: ct);
        return json is null ? StatusCode(502) : await Responder(pedido, json.RootElement, ct);
    }

    private async Task<IActionResult> Responder(CreditosSimulacao.PedidoPix pedido, JsonElement pagamento, CancellationToken ct)
    {
        if (!PixReconciliacao.Confere(pedido, pagamento,config["MercadoPago:CollectorId"])) return StatusCode(502);

        var status = Texto(pagamento, "status");
        await creditos.Atualizar(pedido,pagamento,ct);

        string? copiaECola = null;
        string? qr = null;
        if (status == "pending"
            && pagamento.TryGetProperty("point_of_interaction", out var interacao)
            && interacao.TryGetProperty("transaction_data", out var transacao))
        {
            copiaECola = Texto(transacao, "qr_code");
            qr = Texto(transacao, "qr_code_base64");
        }
        Response.Headers.CacheControl = "no-store";
        return Ok(new { status, copiaECola, qr, preco = pedido.Valor, quantidade = pedido.Creditos });
    }

    private async Task<HttpResponseMessage?> EnviarAsync(HttpRequestMessage request, CancellationToken ct)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        try { return await clientes.CreateClient("MercadoPago").SendAsync(request, ct); }
        catch (Exception ex) when (!ct.IsCancellationRequested &&
            ex is HttpRequestException or OperationCanceledException) { return null; }
    }

    private static string? Texto(JsonElement obj, string campo) =>
        obj.TryGetProperty(campo, out var valor) && valor.ValueKind == JsonValueKind.String
            ? valor.GetString() : null;
}
