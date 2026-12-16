using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SimuladorMegaHair.Infrastructure.Configuration;
using SimuladorMegaHair.Infrastructure.Services;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace SimuladorMegaHair.Tests;

public sealed class OpenAiMascaraTests : IDisposable
{
    private readonly string pasta = Path.Combine(Path.GetTempPath(), "mascara-api-" + Guid.NewGuid().ToString("N"));

    public OpenAiMascaraTests() => Directory.CreateDirectory(pasta);
    public void Dispose() => Directory.Delete(pasta, recursive: true);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EnviaUmaUnicaEdicaoEConservaChamadoresSemMascara(bool usarMascara)
    {
        using var image = new Image<Rgba32>(32, 48, new Rgba32(140, 95, 65));
        var foto = Path.Combine(pasta, "foto.png");
        var mask = Path.Combine(pasta, "mask.png");
        await image.SaveAsPngAsync(foto);
        await image.SaveAsPngAsync(mask);
        using var handler = new CapturaRequisicao();
        using var http = new HttpClient(handler);
        var client = Cliente(http);
        var bytes = usarMascara
            ? await client.EditarCabeloAsync(foto, "preserve face", CancellationToken.None, mask)
            : await client.EditarCabeloAsync(foto, "preserve face", CancellationToken.None);
        Assert.Equal(new byte[] { 1, 2, 3 }, bytes);
        Assert.Equal(1, handler.Chamadas);
        Assert.Equal("1", handler.Campos["n"]);
        Assert.Equal("gpt-image-2.5-sunburst", handler.Campos["model"]);
        Assert.False(handler.Campos.ContainsKey("input_fidelity"));
        Assert.Equal("high", handler.Campos["quality"]);
        Assert.Equal("1024x1536", handler.Campos["size"]);
        Assert.Equal(usarMascara, handler.Campos.ContainsKey("mask"));
    }

    [Fact]
    public async Task FotoVerticalPreservaTodosOsPixelsSemExpandir()
    {
        using var image = new Image<Rgba32>(90, 160, new Rgba32(80, 40, 20));
        var marca = new Rgba32(250, 20, 40);
        image[45, 0] = marca;
        image[45, 159] = marca;
        var foto = Path.Combine(pasta, "vertical.png");
        await image.SaveAsPngAsync(foto);
        using var handler = new CapturaRequisicao();
        using var http = new HttpClient(handler);
        await Cliente(http).EditarCabeloAsync(foto, "preserve face", CancellationToken.None,
            protegerEnquadramento: true);

        using var enviada = Image.Load<Rgba32>(handler.Imagem!);
        Assert.Equal(image.Width, enviada.Width);
        Assert.Equal(image.Height, enviada.Height);
        for (int y = 0; y < image.Height; y++)
            for (int x = 0; x < image.Width; x++)
                Assert.Equal(image[x, y], enviada[x, y]);
        Assert.Equal(await File.ReadAllBytesAsync(foto), handler.Imagem!);
        Assert.Equal(1, handler.Chamadas);
        Assert.Contains("Keep the complete crown and hair tips inside the original frame.", handler.Campos["prompt"]);
        Assert.Contains("Never extend or smear border pixels.", handler.Campos["prompt"]);
    }

    [Fact]
    public async Task RecusaMascaraComOutroTamanhoAntesDeChamarAApi()
    {
        using var image = new Image<Rgba32>(32, 48);
        using var mask = new Image<Rgba32>(16, 24);
        var foto = Path.Combine(pasta, "foto.png");
        var mascara = Path.Combine(pasta, "mask.png");
        await image.SaveAsPngAsync(foto);
        await mask.SaveAsPngAsync(mascara);
        using var handler = new CapturaRequisicao();
        using var http = new HttpClient(handler);
        var client = Cliente(http);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.EditarCabeloAsync(foto, "preserve face", CancellationToken.None, mascara));
        Assert.Equal(0, handler.Chamadas);
    }

    [Theory]
    [InlineData("Extend")]
    [InlineData("Shorten")]
    [InlineData("Recolor")]
    public void PromptPreservaFotometriaENitidez(string modo)
    {
        var prompt = OpenAiHairClient.BuildPromptChatGptStyle("30 cm", "Loiro Mel", "Liso", modo);
        Assert.Contains("exposure, contrast, white balance", prompt);
        Assert.Contains("natural skin color, pores", prompt);
        Assert.Contains("sharp focus", prompt);
        Assert.Contains("original camera framing and head position", prompt);
    }

    private static OpenAiHairClient Cliente(HttpClient http) => new(http,
        Options.Create(new OpenAIOptions { ApiToken = "token-apenas-para-teste", Model = "gpt-image-2.5-sunburst", Quality = "high" }),
        NullLogger<OpenAiHairClient>.Instance);

    private sealed class CapturaRequisicao : HttpMessageHandler
    {
        public byte[]? Imagem { get; private set; }
        public int Chamadas { get; private set; }
        public Dictionary<string, string> Campos { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Chamadas++;
            foreach (var campo in (MultipartFormDataContent)request.Content!)
            {
                var nome = campo.Headers.ContentDisposition!.Name!.Trim('"');
                if (nome == "image") Imagem = await campo.ReadAsByteArrayAsync(ct);
                else Campos[nome] = await campo.ReadAsStringAsync(ct);
            }
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"data\":[{\"b64_json\":\"AQID\"}]}", Encoding.UTF8, "application/json")
            };
        }
    }
}
