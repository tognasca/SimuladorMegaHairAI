using SimuladorMegaHair.Domain.Enums;
using SimuladorMegaHair.Domain.Models;
using SimuladorMegaHair.Infrastructure.Services;
using Xunit;

namespace SimuladorMegaHair.Tests;

public sealed class CoresCabeloTests
{
    public static IEnumerable<object[]> Cores() =>
        CatalogoCoresCabelo.Opcoes.Select(c => new object[] { c.Nome });

    [Theory]
    [MemberData(nameof(Cores))]
    public void TodosOsPromptsReconhecemAsCoresDaTela(string nome)
    {
        var cor = CatalogoCoresCabelo.Obter(nome)!;
        Assert.Equal(cor.Descricao, PromptBuilder.TraduzirCor(nome));
        Assert.Equal(cor.Descricao, KontextPrompt.Cor(nome, out var reconhecida));
        Assert.True(reconhecida);
        Assert.Contains(cor.Descricao, OpenAiHairClient.BuildPromptChatGptStyle("65 cm", nome, "Liso"));
        Assert.All(PromptBuilder.BuildFallbacks("65 cm", nome, "Liso", "Fita Adesiva", HairEditMode.Extend),
            alternativa => Assert.Contains(cor.Descricao, alternativa.prompt));
    }

    [Theory]
    [InlineData("Loiro Ombreado")]
    [InlineData("Morena Iluminada Mel")]
    [InlineData("Morena Iluminada Cobre")]
    [InlineData("Castanho + Cobre")]
    public void IluminadosMantemBaseEscuraETransicao(string nome)
    {
        foreach (var modo in new[] { HairEditMode.Extend, HairEditMode.Shorten, HairEditMode.Recolor })
        {
            var prompt = KontextPrompt.Build("65 cm", nome, "Liso", "Fita Adesiva", modo);
            Assert.DoesNotContain("evenly from roots to ends", prompt);
            Assert.Contains("darker base and roots", prompt);
        }
        Assert.DoesNotContain("all hair evenly", PromptBuilder.BuildInpainting("65 cm", nome, "Liso", "Fita Adesiva", HairEditMode.Extend));
        Assert.Contains("darker base and roots", PromptBuilder.BuildInpainting("65 cm", nome, "Liso", "Fita Adesiva", HairEditMode.Recolor));
    }

    [Theory]
    [InlineData("Loiro Mel")]
    [InlineData("Loiro Dourado")]
    [InlineData("Loiro Amanteigado")]
    [InlineData("Loiro Acobreado")]
    public void TonsQuentesNaoProibemReflexosDourados(string nome)
    {
        Assert.DoesNotContain("overly golden yellow hair", PromptBuilder.BuildNegative(nome));
        Assert.DoesNotContain("orange hair", PromptBuilder.BuildNegative(nome));
    }

    [Theory]
    [InlineData("Balayage")]
    [InlineData("Castanho com luzes")]
    [InlineData("Morena com mechas")]
    [InlineData("Ombré")]
    public void NomesLegadosDeMechasMantemADistribuicao(string nome) =>
        Assert.Contains("darker base and roots", CatalogoCoresCabelo.Distribuicao(nome));

    [Fact]
    public void TomFrioMantemProtecaoContraAmarelado() =>
        Assert.Contains("brassy yellow", PromptBuilder.BuildNegative("Loiro Perolado"));

    [Theory]
    [InlineData("Loiro Ombré", "Loiro Ombreado")]
    [InlineData("Moreno Iluminado", "Morena Iluminada")]
    [InlineData("Moreno Iluminado Mel", "Morena Iluminada Mel")]
    [InlineData("Loiro Pérola", "Loiro Perolado")]
    [InlineData("Loiro Manteiga", "Loiro Amanteigado")]
    public void ReconheceVariacoesDeNome(string entrada, string esperado) =>
        Assert.Equal(esperado, CatalogoCoresCabelo.Obter(entrada)?.Nome);

    [Fact]
    public void CatalogoTemNomesUnicosEAmostrasValidas()
    {
        Assert.Equal(CatalogoCoresCabelo.Opcoes.Count, CatalogoCoresCabelo.Opcoes.Select(c => c.Nome).Distinct().Count());
        foreach (var cor in CatalogoCoresCabelo.Opcoes)
        {
            Assert.Matches("^#[0-9A-Fa-f]{6}$", cor.Escuro);
            Assert.Matches("^#[0-9A-Fa-f]{6}$", cor.Base);
            Assert.Matches("^#[0-9A-Fa-f]{6}$", cor.Claro);
        }
    }
}
