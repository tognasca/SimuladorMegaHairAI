using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace SimuladorMegaHair.Infrastructure.Services;

/// Composição com comportamento conhecido:
///   saída = original onde a zona é 0  |  gerada onde a zona é 255  |  mistura só nas bordas já suavizadas da zona.
/// Não aplica nenhum desfoque adicional. O rosto (buraco da zona) fica byte a byte igual ao original,
/// O retângulo facial é sempre protegido, e a saída informa qualquer diferença nele (esperado: 0).
public static class ComposicaoSegura
{
    public sealed record Resultado(string CaminhoAbsoluto, int PixelsAlteradosNoRosto, double AreaColadaPct);

    public static async Task<Resultado> ComporAsync(
        string basePath, string genPath, string zonaPath, Rectangle rosto,
        string outFolder, CancellationToken ct, string? nomeArquivo = null, bool suavizarBordaRosto = false)
    {
        using var b = await Image.LoadAsync<Rgba32>(basePath, ct);
        using var g = await Image.LoadAsync<Rgba32>(genPath, ct);
        using var z = await Image.LoadAsync<L8>(zonaPath, ct);
        int W = b.Width, H = b.Height;
        if (g.Width != W || g.Height != H) g.Mutate(c => c.Resize(W, H));
        if (z.Width != W || z.Height != H)
            z.Mutate(c => c.Resize(new ResizeOptions
            {
                Size = new Size(W, H),
                Mode = ResizeMode.Stretch,
                Sampler = KnownResamplers.NearestNeighbor
            }));

        int x0 = Math.Clamp(rosto.X, 0, W), x1 = Math.Clamp(rosto.Right, 0, W);
        int y0 = Math.Clamp(rosto.Y, 0, H), y1 = Math.Clamp(rosto.Bottom, 0, H);

        int margemRosto = suavizarBordaRosto ? Math.Clamp(rosto.Width / 16, 4, 20) : 0;
        using var o = b.Clone();
        long colados = 0;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                if (x >= x0 && x < x1 && y >= y0 && y < y1) continue;
                float a = z[x, y].PackedValue / 255f;
                if (a <= 0f) continue;
                if (margemRosto > 0 && x0 < x1 && y0 < y1)
                {
                    int dx = Math.Max(x0 - x, x - x1 + 1);
                    int dy = Math.Max(y0 - y, y - y1 + 1);
                    int distancia = Math.Max(dx, dy);
                    if (distancia < margemRosto)
                    {
                        float t = (float)distancia / margemRosto;
                        a *= t * t * (3f - 2f * t);
                    }
                }
                if (a > 0.5f) colados++;
                var p = b[x, y]; var q = g[x, y];
                o[x, y] = new Rgba32(
                    (byte)(p.R + (q.R - p.R) * a),
                    (byte)(p.G + (q.G - p.G) * a),
                    (byte)(p.B + (q.B - p.B) * a), 255);
            }

        // Confere todos os pixels do rosto protegido na resolução final.
        int alterados = 0;
        for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                var p = b[x, y]; var q = o[x, y];
                if (p.R != q.R || p.G != q.G || p.B != q.B) alterados++;
            }

        Directory.CreateDirectory(outFolder);
        var path = Path.Combine(outFolder, nomeArquivo ?? $"{Guid.NewGuid()}.png");
        await o.SaveAsPngAsync(path, ct);
        return new Resultado(path, alterados, colados / (double)((long)W * H));
    }

    public static async Task<string> CriarMascaraEdicaoAsync(
        string zonaPath, Rectangle rosto, string outFolder, CancellationToken ct)
    {
        using var zona = await Image.LoadAsync<L8>(zonaPath, ct);
        using var mascara = new Image<Rgba32>(zona.Width, zona.Height);
        for (int y = 0; y < zona.Height; y++)
            for (int x = 0; x < zona.Width; x++)
            {
                var protegido = x >= rosto.X && x < rosto.Right && y >= rosto.Y && y < rosto.Bottom;
                var alpha = protegido ? (byte)255 : (byte)(255 - zona[x, y].PackedValue);
                mascara[x, y] = new Rgba32(0, 0, 0, alpha);
            }

        Directory.CreateDirectory(outFolder);
        var path = Path.Combine(outFolder, $"edicao_{Guid.NewGuid():N}.png");
        await mascara.SaveAsPngAsync(path, ct);
        return path;
    }

}