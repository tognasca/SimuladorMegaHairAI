using Microsoft.Extensions.Logging.Abstractions;
using SimuladorMegaHair.Infrastructure.Services;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using Xunit;

namespace SimuladorMegaHair.Tests;

public sealed class FidelidadeFotoTests : IDisposable
{
    private readonly string pasta = Path.Combine(Path.GetTempPath(), "fidelidade-" + Guid.NewGuid().ToString("N"));

    public FidelidadeFotoTests() => Directory.CreateDirectory(pasta);
    public void Dispose() => Directory.Delete(pasta, recursive: true);

    [Fact]
    public async Task PreparacaoNaoAmpliaNemDesfocaFotoMenor()
    {
        using var original = Textura(128, 192);
        var entrada = Path.Combine(pasta, "original.png");
        await original.SaveAsPngAsync(entrada);
        var path = await ImagePreparer.PrepararParaOpenAiAsync(entrada, pasta, 1536);
        using var preparada = Image.Load<Rgba32>(path);
        Assert.Equal(original.Size, preparada.Size);
        for (var y = 0; y < original.Height; y++)
            for (var x = 0; x < original.Width; x++)
                Assert.Equal(original[x, y], preparada[x, y]);
    }

    [Fact]
    public async Task PreparacaoReduzSemMudarProporcao()
    {
        using var original = Textura(400, 600);
        var entrada = Path.Combine(pasta, "grande.png");
        await original.SaveAsPngAsync(entrada);
        var path = await ImagePreparer.PrepararParaOpenAiAsync(entrada, pasta, 300);
        using var preparada = Image.Load<Rgba32>(path);
        Assert.Equal(200, preparada.Width);
        Assert.Equal(300, preparada.Height);
    }

    [Fact]
    public async Task RostoENitidezPermanecemOriginaisMesmoSeMascaraCobrirRosto()
    {
        using var original = Textura(192, 288);
        using var gerada = new Image<Rgba32>(96, 144, new Rgba32(210, 210, 210));
        using var zona = new Image<L8>(96, 144);
        for (var y = 10; y < 120; y++)
            for (var x = 10; x < 70; x++)
                zona[x, y] = new L8(255);
        var rosto = new Rectangle(64, 50, 64, 80);
        var entrada = Path.Combine(pasta, "original.png");
        var saidaIa = Path.Combine(pasta, "ia-palidez.png");
        var mask = Path.Combine(pasta, "zona.png");
        await original.SaveAsPngAsync(entrada);
        await gerada.SaveAsPngAsync(saidaIa);
        await zona.SaveAsPngAsync(mask);

        var resultado = await ComposicaoSegura.ComporAsync(entrada, saidaIa, mask, rosto, pasta, CancellationToken.None);
        using var composta = Image.Load<Rgba32>(resultado.CaminhoAbsoluto);
        Assert.Equal(original.Size, composta.Size);
        Assert.Equal(0, resultado.PixelsAlteradosNoRosto);
        Assert.True(resultado.AreaColadaPct > 0);
        for (var y = rosto.Top; y < rosto.Bottom; y++)
            for (var x = rosto.Left; x < rosto.Right; x++)
                Assert.Equal(original[x, y], composta[x, y]);
        Assert.Equal(original[0, 0], composta[0, 0]);
        Assert.Equal(new Rgba32(210, 210, 210), composta[30, 40]);
    }

    [Fact]
    public async Task MascaraDaApiProtegeRostoEEditaSomenteZonaPermitida()
    {
        using var zona = new Image<L8>(80, 120, new L8(255));
        zona[0, 0] = new L8(0);
        zona[1, 1] = new L8(128);
        var rosto = new Rectangle(20, 20, 30, 40);
        var entrada = Path.Combine(pasta, "zona.png");
        await zona.SaveAsPngAsync(entrada);
        var path = await ComposicaoSegura.CriarMascaraEdicaoAsync(entrada, rosto, pasta, CancellationToken.None);
        using var mascara = Image.Load<Rgba32>(path);
        Assert.Equal(zona.Size, mascara.Size);
        Assert.Equal(255, mascara[0, 0].A);
        Assert.Equal(127, mascara[1, 1].A);
        Assert.Equal(0, mascara[70, 100].A);
        for (var y = rosto.Top; y < rosto.Bottom; y++)
            for (var x = rosto.Left; x < rosto.Right; x++)
                Assert.Equal(255, mascara[x, y].A);
    }

    [Fact]
    public async Task AlinhaCabeloDeslocadoAntesDeComporORostoOriginal()
    {
        using var original = Textura(160, 240);
        using var editada = original.Clone();
        using var zona = new Image<L8>(160, 240);
        var corCabelo = new Rgba32(30, 15, 5);
        for (var y = 20; y < 140; y++)
            for (var x = 20; x < 45; x++)
            {
                zona[x, y] = new L8(255);
                editada[x, y] = corCabelo;
            }
        using var deslocada = new Image<Rgba32>(160, 240);
        deslocada.Mutate(c => c.DrawImage(editada, new Point(4, 2), 1f));
        var entrada = Path.Combine(pasta, "original.png");
        var gerada = Path.Combine(pasta, "deslocada.png");
        var mask = Path.Combine(pasta, "zona.png");
        await original.SaveAsPngAsync(entrada);
        await deslocada.SaveAsPngAsync(gerada);
        await zona.SaveAsPngAsync(mask);
        var alinhada = await GeneratedAligner.AlinharAsync(
            entrada, gerada, mask, pasta, NullLogger.Instance, CancellationToken.None);
        var rosto = new Rectangle(60, 40, 45, 65);
        var resultado = await ComposicaoSegura.ComporAsync(entrada, alinhada, mask, rosto, pasta, CancellationToken.None);
        using var composta = Image.Load<Rgba32>(resultado.CaminhoAbsoluto);
        Assert.Equal(corCabelo, composta[20, 60]);
        Assert.Equal(corCabelo, composta[30, 60]);
        Assert.Equal(corCabelo, composta[44, 60]);
        for (var y = rosto.Top; y < rosto.Bottom; y++)
            for (var x = rosto.Left; x < rosto.Right; x++)
                Assert.Equal(original[x, y], composta[x, y]);
    }

    [Fact]
    public async Task BordaDoRostoMisturaSemAlterarPixelsProtegidos()
    {
        var foto = Path.Combine(pasta, "foto-borda.png");
        var gerada = Path.Combine(pasta, "gerada-borda.png");
        var mascara = Path.Combine(pasta, "mascara-borda.png");
        var corOriginal = new Rgba32(80, 80, 80);
        var corGerada = new Rgba32(220, 220, 220);
        using var original = new Image<Rgba32>(160, 180, corOriginal);
        using var editada = new Image<Rgba32>(160, 180, corGerada);
        using var zona = new Image<L8>(160, 180, new L8(255));
        await original.SaveAsPngAsync(foto);
        await editada.SaveAsPngAsync(gerada);
        await zona.SaveAsPngAsync(mascara);

        var rosto = new Rectangle(40, 40, 80, 80);
        var resultado = await ComposicaoSegura.ComporAsync(
            foto, gerada, mascara, rosto, pasta, CancellationToken.None, suavizarBordaRosto: true);
        using var composta = Image.Load<Rgba32>(resultado.CaminhoAbsoluto);
        Assert.Equal(0, resultado.PixelsAlteradosNoRosto);
        Assert.Equal(corOriginal, composta[40, 75]);
        Assert.InRange(composta[39, 75].R, (byte)81, (byte)219);
        Assert.Equal(corGerada, composta[33, 75]);
    }

    private static Image<Rgba32> Textura(int largura, int altura)
    {
        var image = new Image<Rgba32>(largura, altura);
        for (var y = 0; y < altura; y++)
            for (var x = 0; x < largura; x++)
                image[x, y] = new Rgba32((byte)(20 + (x * 37 + y * 17) % 211),
                    (byte)(20 + (x * 7 + y * 29) % 211), (byte)(20 + (x * 11 + y * 3) % 211));
        return image;
    }
}
