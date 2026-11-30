using System.Reflection;
using SimuladorMegaHair.Infrastructure.Services;
using Xunit;

namespace SimuladorMegaHair.Tests;

public sealed class AlinhamentoRapidoTests
{
    private static readonly MethodInfo Matcher = typeof(GeneratedAligner)
        .GetMethod("BestShift", BindingFlags.NonPublic | BindingFlags.Static)!;

    [Theory]
    [InlineData(0, 0, 120, 160, 0, 0)]
    [InlineData(7, -9, 120, 160, 0, 0)]
    [InlineData(-10, 10, 120, 160, 0, 0)]
    [InlineData(10, -10, 120, 160, 0, 0)]
    [InlineData(-3, 5, 100, 160, 10, 0)]
    [InlineData(6, 4, 120, 140, 0, 10)]
    [InlineData(2, -6, 144, 180, -12, -10)]
    public void MantemOMelhorAlinhamentoDaBuscaCompleta(
        int tx, int ty, int gw, int gh, int ox, int oy)
    {
        const int w = 120, h = 160;
        var random = new Random(147);
        var original = Enumerable.Range(0, w * h).Select(_ => (float)random.Next(511)).ToArray();
        var valid = Enumerable.Range(0, w * h).Select(_ => random.Next(4) != 0).ToArray();
        var generated = Enumerable.Range(0, gw * gh).Select(_ => (float)random.Next(511)).ToArray();
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int gx = x - ox - tx, gy = y - oy - ty;
                if (gx >= 0 && gx < gw && gy >= 0 && gy < gh)
                    generated[gy * gw + gx] = original[y * w + x];
            }
        var expected = Completa(original, valid, w, h, generated, gw, gh, ox, oy);
        var actual = Executar(original, valid, w, h, generated, gw, gh, ox, oy);
        Assert.Equal(expected, actual);
        Assert.Equal((tx, ty), (actual.tx, actual.ty));
    }

    [Theory]
    [InlineData(12)]
    [InlineData(73)]
    [InlineData(901)]
    public void PodaNaoEliminaOMelhorResultadoComRuido(int seed)
    {
        const int w = 100, h = 140, gw = 80, gh = 130;
        var random = new Random(seed);
        var original = Enumerable.Range(0, w * h).Select(_ => (float)random.Next(511)).ToArray();
        var valid = Enumerable.Range(0, w * h).Select(_ => random.Next(3) != 0).ToArray();
        var generated = Enumerable.Range(0, gw * gh).Select(_ => (float)random.Next(511)).ToArray();
        Assert.Equal(Completa(original, valid, w, h, generated, gw, gh, 10, 5),
            Executar(original, valid, w, h, generated, gw, gh, 10, 5));
    }

    [Fact]
    public void ImagemSemContrastePreservaPosicaoOriginalEmEmpate()
    {
        const int w = 100, h = 140;
        var edges = new float[w * h];
        var valid = Enumerable.Repeat(true, edges.Length).ToArray();
        Assert.Equal((0d, 0, 0), Executar(edges, valid, w, h, edges, w, h, 0, 0));
    }

    [Fact]
    public void MenosDe500PontosContinuaUsandoFallbackSemDeslocamento()
    {
        var edges = new float[80 * 80];
        var valid = new bool[edges.Length];
        for (int i = 0; i < 300; i++) valid[i] = true;
        Assert.Equal((double.MaxValue, 0, 0), Executar(edges, valid, 80, 80, edges, 80, 80, 0, 0));
    }

    private static (double score, int tx, int ty) Executar(
        float[] oe, bool[] valid, int aw, int ah, float[] ge, int gw, int gh, int ox, int oy)
        => ((double, int, int))Matcher.Invoke(null, new object[] { oe, valid, aw, ah, ge, gw, gh, ox, oy })!;

    // Referência anterior, exaustiva. Confere a equivalência numérica da otimização.
    private static (double score, int tx, int ty) Completa(
        float[] oe, bool[] valid, int aw, int ah, float[] ge, int gw, int gh, int ox, int oy)
    {
        double best = double.MaxValue; int bestTx = 0, bestTy = 0;
        for (int ty = -10; ty <= 10; ty++)
            for (int tx = -10; tx <= 10; tx++)
            {
                double sum = 0; int n = 0;
                for (int y = 6; y < ah - 6; y += 2)
                {
                    int gy = y - oy - ty;
                    if (gy < 3 || gy >= gh - 3) continue;
                    for (int x = 6; x < aw - 6; x += 2)
                    {
                        if (!valid[y * aw + x]) continue;
                        int gx = x - ox - tx;
                        if (gx < 3 || gx >= gw - 3) continue;
                        sum += Math.Abs(oe[y * aw + x] - ge[gy * gw + gx]);
                        n++;
                    }
                }
                if (n < 500) continue;
                double score = sum / n;
                if (score < best) { best = score; bestTx = tx; bestTy = ty; }
            }
        return (best, bestTx, bestTy);
    }
}
