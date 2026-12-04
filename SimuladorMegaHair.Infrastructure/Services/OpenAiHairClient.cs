using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SimuladorMegaHair.Infrastructure.Configuration;
using SimuladorMegaHair.Domain.Models;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;

namespace SimuladorMegaHair.Infrastructure.Services;

/// <summary>
/// Cliente OpenAI GPT Image — mesma família de modelo do ChatGPT.
/// Foto + prompt curto. Sem máscara obrigatória.
/// </summary>
public sealed class OpenAiHairClient
{
    private readonly HttpClient _http;
    private readonly OpenAIOptions _opts;
    private readonly ILogger<OpenAiHairClient> _log;

    private const string EditsUrl = "https://api.openai.com/v1/images/edits";

    public OpenAiHairClient(HttpClient http, IOptions<OpenAIOptions> opts, ILogger<OpenAiHairClient> log)
    {
        _http = http;
        _opts = opts.Value;
        _log = log;
    }

    public bool Configurado =>
        !string.IsNullOrWhiteSpace(_opts.ApiToken)
        && !string.IsNullOrWhiteSpace(_opts.Model);

    public async Task<byte[]> EditarCabeloAsync(
        string imagemPngPath, string prompt, CancellationToken ct, string? mascaraPngPath = null,
        bool protegerEnquadramento = false)
    {
        if (!Configurado)
            throw new InvalidOperationException(
                "OpenAI não configurada. Defina OpenAI:ApiToken (OpenAI__ApiToken) e Model=gpt-image-2.5-sunburst.");

        // Preferir retrato quando a foto original é mais alta que larga (evita cortar o corpo).
        var size = string.IsNullOrWhiteSpace(_opts.Size) ? "1024x1024" : _opts.Size;
        if (size is "1024x1024" or "auto" or "")
        {
            try
            {
                var info = SixLabors.ImageSharp.Image.Identify(imagemPngPath);
                if (info is not null && info.Height > info.Width * 1.1)
                    size = "1024x1536";
                else if (info is not null && info.Width > info.Height * 1.1)
                    size = "1536x1024";
            }
            catch { /* mantém size configurado */ }
        }

        await using Stream imageStream = protegerEnquadramento && mascaraPngPath is null
            && (size is "1024x1536" or "1024x1024" or "1536x1024")
            ? await PrepararEnquadramentoAsync(imagemPngPath, size, ct)
            : File.OpenRead(imagemPngPath);
        if (protegerEnquadramento)
            prompt += " Keep the complete head, crown and hair tips inside the frame. " +
                      "Preserve the empty space above the crown. Do not zoom in, crop, or move the subject.";
        using var form = new MultipartFormDataContent();

        form.Add(new StringContent(_opts.Model), "model");
        form.Add(new StringContent(prompt), "prompt");
        form.Add(new StringContent(size), "size");
        form.Add(new StringContent("1"), "n");

        if (_opts.Model.Contains("gpt-image", StringComparison.OrdinalIgnoreCase))
        {
            if (!string.IsNullOrWhiteSpace(_opts.Quality))
                form.Add(new StringContent(_opts.Quality), "quality");
            // GPT Image 2.x does not accept the legacy fidelity override.
            if (_opts.Model.Equals("gpt-image-1.5", StringComparison.OrdinalIgnoreCase) ||
                _opts.Model.StartsWith("gpt-image-1.5-", StringComparison.OrdinalIgnoreCase))
                form.Add(new StringContent("high"), "input_fidelity");
        }

        var imageContent = new StreamContent(imageStream);
        imageContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(imageContent, "image", "image.png");

        await using var maskStream = mascaraPngPath is null ? null : File.OpenRead(mascaraPngPath);
        if (maskStream is not null)
        {
            var originalInfo = SixLabors.ImageSharp.Image.Identify(imagemPngPath);
            var maskInfo = SixLabors.ImageSharp.Image.Identify(mascaraPngPath!);
            if (originalInfo is null || maskInfo is null
                || originalInfo.Width != maskInfo.Width || originalInfo.Height != maskInfo.Height)
                throw new InvalidOperationException("A máscara de edição deve ter as mesmas dimensões da foto.");

            var maskContent = new StreamContent(maskStream);
            maskContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            form.Add(maskContent, "mask", "mask.png");
        }

        using var req = new HttpRequestMessage(HttpMethod.Post, EditsUrl);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _opts.ApiToken);
        req.Content = form;

        _log.LogInformation("[OPENAI] model={Model} size={Size}", _opts.Model, size);
        _log.LogInformation("[OPENAI] quality={Quality} mask={Mask}", _opts.Quality, mascaraPngPath is not null);

        using var resp = await _http.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);

        if (!resp.IsSuccessStatusCode)
        {
            _log.LogError("[OPENAI] {Status} {Body}", resp.StatusCode, body);
            throw new HttpRequestException(
                $"Erro OpenAI: {(int)resp.StatusCode} — {body}", null, resp.StatusCode);
        }

        using var doc = JsonDocument.Parse(body);
        var root = doc.RootElement;
        if (!root.TryGetProperty("data", out var data) || data.GetArrayLength() == 0)
            throw new InvalidOperationException("Resposta OpenAI sem data[].");

        var item = data[0];
        if (item.TryGetProperty("b64_json", out var b64))
            return Convert.FromBase64String(b64.GetString()!);

        if (item.TryGetProperty("url", out var urlEl))
            return await _http.GetByteArrayAsync(urlEl.GetString()!, ct);

        throw new InvalidOperationException("Resposta OpenAI sem b64_json nem url.");
    }

    private static async Task<Stream> PrepararEnquadramentoAsync(string caminho, string tamanho, CancellationToken ct)
    {
        using var foto = await Image.LoadAsync<Rgba32>(caminho, ct);
        var (proporcaoLargura, proporcaoAltura) = tamanho switch
        {
            "1024x1536" => (2, 3),
            "1536x1024" => (3, 2),
            _ => (1, 1)
        };

        // Expande a tela sem cortar nem redimensionar a foto já preparada.
        var alturaMinima = (int)Math.Ceiling(foto.Height / 0.86);
        var escala = Math.Max(
            (foto.Width + proporcaoLargura - 1) / proporcaoLargura,
            (alturaMinima + proporcaoAltura - 1) / proporcaoAltura);
        int largura = escala * proporcaoLargura, altura = escala * proporcaoAltura;
        int margemTopo = (int)Math.Ceiling(altura * 0.10);
        int margemLateral = (largura - foto.Width) / 2;
        using var quadro = new Image<Rgba32>(largura, altura);
        // Estende os pixels das bordas para dar contexto à IA sem inserir uma moldura.
        for (int y = 0; y < altura; y++)
        {
            ct.ThrowIfCancellationRequested();
            int origemY = Math.Clamp(y - margemTopo, 0, foto.Height - 1);
            for (int x = 0; x < largura; x++)
                quadro[x, y] = foto[Math.Clamp(x - margemLateral, 0, foto.Width - 1), origemY];
        }

        var stream = new MemoryStream();
        try
        {
            await quadro.SaveAsPngAsync(stream, ct);
            stream.Position = 0;
            return stream;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    public static string BuildPromptChatGptStyle(
        string comprimento, string cor, string tipoCabelo, string modo = "Extend")
    {
        var corEn = MapCor(cor);
        var texEn = MapTextura(tipoCabelo);
        var (lenEn, whereEn) = MapComprimento(comprimento);
        var limite = ComprimentosCabelo.Obter(comprimento)?.Instrucao ?? "";

        if (string.Equals(modo, "Recolor", StringComparison.OrdinalIgnoreCase))
        {
            return PromptBuilder.PreservarQualidade +
                "Keep the exact same person, face, body, clothing, pose, lighting and background. " +
                $"Only change the hair color to {corEn}, same length and style. " +
                "Photorealistic photograph, no accessories, no headband, no ponytail.";
        }

        if (string.Equals(modo, "Shorten", StringComparison.OrdinalIgnoreCase))
        {
            return PromptBuilder.PreservarQualidade +
                "Keep the exact same person, face, body, clothing, pose, lighting and background. " +
                $"Only change the hair to {corEn} {texEn} hair, {lenEn}, ending {whereEn}, worn loose and down. " + limite + " " +
                "No ponytail, no bun, no braid, no headband, no accessories. Photorealistic photograph.";
        }

        return PromptBuilder.PreservarQualidade +
            "Keep the exact same person, the exact same face, body, clothing, pose, lighting and background. " +
            $"Only change the hair to realistic {corEn} hair with {texEn} texture, {lenEn}, ending {whereEn}. " +
            limite + " " +
            "Hair must be completely loose and down — no ponytail, no pigtails, no bun, no braid, no headband, " +
            "no hair tie, no clips, no accessories. Seamless blend at the roots, natural gravity, photorealistic. " +
            "This is a professional virtual hair-extension preview, not a new portrait.";
    }

    private static string MapCor(string? cor)
    {
        if (CatalogoCoresCabelo.Obter(cor) is { } catalogada) return catalogada.Descricao;
        var c = (cor ?? "").ToLowerInvariant()
            .Replace("á", "a").Replace("ã", "a").Replace("é", "e").Replace("ê", "e")
            .Replace("í", "i").Replace("ó", "o").Replace("ô", "o").Replace("ú", "u");
        if (c.Contains("platin") || c.Contains("branco")) return "icy platinum blonde";
        if (c.Contains("loiro") && c.Contains("escuro")) return "dark blonde with soft ash-brown undertones";
        if (c.Contains("loiro") && c.Contains("claro")) return "light golden blonde";
        if (c.Contains("loiro") || c.Contains("blond")) return "golden blonde";
        if (c.Contains("ruivo") || c.Contains("cobre")) return "warm copper red";
        if (c.Contains("castanho") && c.Contains("claro")) return "light brown";
        if (c.Contains("castanho") && c.Contains("escuro")) return "dark brown";
        if (c.Contains("castanho") || c.Contains("brown")) return "medium brown";
        if (c.Contains("preto") || c.Contains("black")) return "natural black";
        if (c.Contains("chocolate")) return "rich chocolate brown";
        if (c.Contains("mel")) return "honey blonde";
        if (c.Contains("grisalh") || c.Contains("prata")) return "silver gray";
        return string.IsNullOrWhiteSpace(cor) ? "natural matching the roots" : cor.Trim();
    }

    private static string MapTextura(string? tipo)
    {
        var t = (tipo ?? "").ToLowerInvariant();
        if (t.Contains("cresp") || t.Contains("afro")) return "tight coily";
        if (t.Contains("cach") || t.Contains("curl")) return "defined curly";
        if (t.Contains("ondul") || t.Contains("wav")) return "soft wavy";
        return "straight sleek";
    }

    private static (string len, string where) MapComprimento(string? c)
    {
        var alvo = ComprimentosCabelo.Obter(c) ?? ComprimentosCabelo.Obter("60 cm")!;
        return (alvo.Descricao, alvo.Destino);
    }
}
