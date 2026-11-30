using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;

namespace SimuladorMegaHair.Infrastructure.Services;

public static class SegmentacaoLocalCabelo
{
    private const int Lado = 256;
    private const int Classes = 6;
    private const int Cabelo = 1;
    public const string ArquivoModelo = "selfie-cabelo.onnx";

    private static readonly Lazy<InferenceSession> Sessao = new(() =>
    {
        var caminho = Path.Combine(AppContext.BaseDirectory, "Models", ArquivoModelo);
        if (!File.Exists(caminho))
            throw new InvalidOperationException("Modelo local de cabelo ausente. Atualize a imagem Docker da API.");
        using var opcoes = new SessionOptions { IntraOpNumThreads = 2, InterOpNumThreads = 1 };
        return new InferenceSession(caminho, opcoes);
    });

    public static async Task<Image<L8>> DetectarAsync(string caminho, CancellationToken ct)
    {
        using var foto = await Image.LoadAsync<Rgb24>(caminho, ct);
        foto.Mutate(x => x.Resize(Lado, Lado, KnownResamplers.Triangle));
        var entrada = new DenseTensor<float>(new[] { 1, Lado, Lado, 3 });
        for (int y = 0; y < Lado; y++)
            for (int x = 0; x < Lado; x++)
            {
                var p = foto[x, y];
                entrada[0, y, x, 0] = p.R / 255f;
                entrada[0, y, x, 1] = p.G / 255f;
                entrada[0, y, x, 2] = p.B / 255f;
            }

        ct.ThrowIfCancellationRequested();
        using var saida = Sessao.Value.Run(new[] { NamedOnnxValue.CreateFromTensor("input_29", entrada) });
        ct.ThrowIfCancellationRequested();
        var logits = saida.Single().AsTensor<float>();
        if (!logits.Dimensions.SequenceEqual(new[] { 1, Lado, Lado, Classes }))
            throw new InvalidOperationException("Saída incompatível do segmentador de cabelo.");
        var mascara = new Image<L8>(Lado, Lado);
        for (int y = 0; y < Lado; y++)
            for (int x = 0; x < Lado; x++)
            {
                float cabelo = logits[0, y, x, Cabelo];
                double total = 0;
                for (int classe = 0; classe < Classes; classe++)
                    total += Math.Exp(logits[0, y, x, classe] - cabelo);
                double probabilidade = 1.0 / total;
                // Rejeita baixa confiança e suaviza a transição dentro da região detectada.
                double peso = Math.Clamp((probabilidade - 0.50) / 0.35, 0, 1);
                mascara[x, y] = new L8(double.IsFinite(peso) ? (byte)(peso * 255) : (byte)0);
            }
        return mascara;
    }

    public static bool TemCabelo(Image<L8> mascara)
    {
        int encontrados = 0;
        for (int y = 0; y < mascara.Height; y++)
            for (int x = 0; x < mascara.Width; x++)
                if (mascara[x, y].PackedValue >= 128 && ++encontrados >= 24)
                    return true;
        return false;
    }

    // Cabelo novo entra na foto. Onde havia cabelo antigo, entra a reconstrução
    // feita pela IA. Fora da união das regiões, os pixels originais permanecem.
    public static Image<L8> Unir(Image<L8> primeira, Image<L8>? segunda, int largura, int altura)
    {
        var resultado = primeira.Clone(x => x.Resize(largura, altura, KnownResamplers.Triangle));
        if (segunda is null) return resultado;
        using var outra = segunda.Clone(x => x.Resize(largura, altura, KnownResamplers.Triangle));
        for (int y = 0; y < altura; y++)
            for (int x = 0; x < largura; x++)
                if (outra[x, y].PackedValue > resultado[x, y].PackedValue)
                    resultado[x, y] = outra[x, y];
        return resultado;
    }
}
