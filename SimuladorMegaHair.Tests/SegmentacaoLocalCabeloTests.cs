using SimuladorMegaHair.Infrastructure.Services;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace SimuladorMegaHair.Tests;

public sealed class SegmentacaoLocalCabeloTests
{
    [Fact]
    public async Task ComposicaoRemoveCabeloAntigoEAdicionaNovoSemCopiarMaosNemFundo()
    {
        string pasta = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pasta);
        try
        {
            var foto = Path.Combine(pasta, "foto.png");
            var gerada = Path.Combine(pasta, "gerada.png");
            var mascara = Path.Combine(pasta, "mascara.png");
            var original = new Rgba32(83, 29, 61);
            var novo = new Rgba32(218, 149, 68);
            using var baseFoto = new Image<Rgba32>(64, 96, original);
            using var ia = new Image<Rgba32>(64, 96, novo);
            using var cabeloAntigo = new Image<L8>(64, 96);
            using var cabeloNovo = new Image<L8>(64, 96);
            cabeloAntigo[12, 73] = new L8(255);
            cabeloNovo[49, 55] = new L8(255);
            cabeloNovo[32, 20] = new L8(255); // Mesmo se o segmentador errar sobre o rosto.
            await baseFoto.SaveAsPngAsync(foto);
            await ia.SaveAsPngAsync(gerada);
            using var uniao = SegmentacaoLocalCabelo.Unir(cabeloAntigo, cabeloNovo, 64, 96);
            await uniao.SaveAsPngAsync(mascara);

            var resultado = await ComposicaoSegura.ComporAsync(
                foto, gerada, mascara, new Rectangle(22, 12, 20, 24), pasta, CancellationToken.None,
                suavizarBordaRosto: true);
            using var composta = await Image.LoadAsync<Rgba32>(resultado.CaminhoAbsoluto);
            Assert.Equal(novo, composta[12, 73]);
            Assert.Equal(novo, composta[49, 55]);
            Assert.Equal(0, resultado.PixelsAlteradosNoRosto);
            for (int y = 0; y < 96; y++)
                for (int x = 0; x < 64; x++)
                    if ((x, y) != (12, 73) && (x, y) != (49, 55))
                        Assert.Equal(original, composta[x, y]);
        }
        finally { Directory.Delete(pasta, recursive: true); }
    }

    [Fact]
    public async Task ModeloOnnxDoDockerExecutaSemServicoExterno()
    {
        var modelo = Environment.GetEnvironmentVariable("MODELO_CABELO_TESTE");
        if (string.IsNullOrEmpty(modelo)) return; // A CI fornece e valida o arquivo.
        string pastaModelos = Path.Combine(AppContext.BaseDirectory, "Models");
        Directory.CreateDirectory(pastaModelos);
        File.Copy(modelo, Path.Combine(pastaModelos, SegmentacaoLocalCabelo.ArquivoModelo), overwrite: true);
        string foto = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".png");
        try
        {
            using var imagem = new Image<Rgb24>(128, 192, new Rgb24(242, 242, 242));
            await imagem.SaveAsPngAsync(foto);
            using var mascara = await SegmentacaoLocalCabelo.DetectarAsync(foto, CancellationToken.None);
            Assert.Equal(new Size(256, 256), mascara.Size);
            Assert.False(SegmentacaoLocalCabelo.TemCabelo(mascara));
        }
        finally { File.Delete(foto); }
    }
}
