using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace SimuladorMegaHair.Infrastructure.Services;

public static class ImagePreparer
{
    /// <summary>
    /// Orienta a foto e converte para PNG, reduzindo apenas quando excede o limite informado.
    /// </summary>
    public static async Task<string> PrepararParaOpenAiAsync(
        string inputPath,
        string outputFolder,
        int tamanho = 1024,
        CancellationToken cancellationToken = default)
    {
        using var image = await Image.LoadAsync<Rgba32>(inputPath, cancellationToken);

        if (tamanho <= 0) throw new ArgumentOutOfRangeException(nameof(tamanho));
        image.Mutate(ctx => ctx.AutoOrient());
        if (image.Width > tamanho || image.Height > tamanho)
        {
            image.Mutate(ctx => ctx.Resize(new ResizeOptions
            {
                Size = new Size(tamanho, tamanho),
                Mode = ResizeMode.Max,
                Position = AnchorPositionMode.Center
            }));
        }

        Directory.CreateDirectory(outputFolder);
        var outputPath = Path.Combine(outputFolder, $"prep_{Guid.NewGuid()}.png");
        await image.SaveAsPngAsync(outputPath, cancellationToken);

        return outputPath;
    }
}