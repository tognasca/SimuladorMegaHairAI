using SimuladorMegaHair.Domain.Enums;
using SimuladorMegaHair.Domain.Models;
using SimuladorMegaHair.Infrastructure.Services;
using Xunit;

namespace SimuladorMegaHair.Tests;

public sealed class ComprimentosCabeloTests
{
    public static IEnumerable<object[]> Tamanhos() => ComprimentosCabelo.Opcoes.Select(cm => new object[] { cm });

    [Theory]
    [MemberData(nameof(Tamanhos))]
    public void CaminhosDeGeracaoUsamOMesmoAlvo(int cm)
    {
        var tamanho = $"{cm} cm";
        var alvo = ComprimentosCabelo.Obter(tamanho)!;
        Assert.Equal(alvo.Descricao, PromptBuilder.TraduzirComprimentoFeminino(tamanho));
        var prompts = new[]
        {
            OpenAiHairClient.BuildPromptChatGptStyle(tamanho, "Castanho Escuro", "Liso"),
            KontextPrompt.Build(tamanho, "Castanho Escuro", "Liso", "Fita Adesiva", HairEditMode.Extend),
            KontextPrompt.BuildGuiado("Castanho Escuro", "Liso", tamanho),
            KontextPrompt.BuildFill("Castanho Escuro", "Liso", tamanho),
            PromptBuilder.BuildInstrucao(tamanho, "Castanho Escuro", "Liso")
        };
        Assert.All(prompts, prompt => Assert.Contains(alvo.Instrucao, prompt));
        Assert.All(PromptBuilder.BuildFallbacks(tamanho, "Castanho Escuro", "Liso", "Fita Adesiva", HairEditMode.Extend),
            alternativa => Assert.Contains(alvo.Instrucao, alternativa.prompt));
    }

    [Theory]
    [InlineData("Liso")]
    [InlineData("Ondulado")]
    [InlineData("Cacheado")]
    [InlineData("Crespo")]
    public void TrintaCentimetrosParaNosOmbros(string textura)
    {
        var prompts = new[]
        {
            OpenAiHairClient.BuildPromptChatGptStyle("30 cm", "Loiro Mel", textura),
            OpenAiHairClient.BuildPromptChatGptStyle("30cm", "Loiro Mel", textura, "Shorten"),
            KontextPrompt.Build("30 cm", "Loiro Mel", textura, "Fita Adesiva", HairEditMode.Extend),
            PromptBuilder.BuildInpainting("30 cm", "Loiro Mel", textura, "Fita Adesiva", HairEditMode.Shorten)
        };
        Assert.All(prompts, prompt =>
        {
            Assert.Contains("at or above the shoulder line", prompt);
            Assert.Contains("remove the excess below the target", prompt);
            Assert.DoesNotContain("apply realistic long", prompt);
            Assert.DoesNotContain("over both shoulders and the chest", prompt);
        });
    }

    [Fact]
    public void ReferenciasVisuaisDiferenciamOsSeteTamanhos() =>
        Assert.Equal(7, ComprimentosCabelo.Opcoes.Select(cm => ComprimentosCabelo.Obter($"{cm}cm")!.Destino).Distinct().Count());

    [Fact]
    public void RecolorirPreservaOComprimentoExistente()
    {
        var prompts = PromptBuilder.BuildFallbacks("30 cm", "Chocolate", "Liso", "Fita Adesiva", HairEditMode.Recolor)
            .Select(p => p.prompt).Append(OpenAiHairClient.BuildPromptChatGptStyle("30 cm", "Chocolate", "Liso", "Recolor"));
        Assert.All(prompts, prompt => Assert.DoesNotContain("remove the excess below the target", prompt));
    }

    [Fact]
    public void FotoCortadaMantemOEnquadramento()
    {
        var prompt = KontextPrompt.Build("85 cm", "Chocolate", "Liso", "Fita Adesiva", HairEditMode.Extend, foraDoQuadro: true);
        Assert.Contains("Keep the original framing", prompt);
        Assert.Contains("bottom edge", prompt);
    }
}
