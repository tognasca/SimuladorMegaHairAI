using System.Text.RegularExpressions;

namespace SimuladorMegaHair.Domain.Models;

public sealed record ReferenciaComprimento(
    int Centimetros, string Descricao, string Destino, string Restricao, string Referencia)
{
    public string Instrucao =>
        $"The requested finished hair length is approximately {Centimetros} cm from the scalp. " +
        $"The visible hair tips must end {Destino}. {Restricao} " +
        "Match this visible finished length for straight, wavy and curly textures. " +
        "If the original hair is longer, remove the excess below the target and reconstruct the clothing or background there.";
}

public static class ComprimentosCabelo
{
    public static IReadOnlyList<int> Opcoes { get; } = Array.AsReadOnly(new[] { 30, 40, 45, 55, 65, 75, 85 });

    public static ReferenciaComprimento? Obter(string? comprimento)
    {
        var numero = Regex.Match(comprimento ?? "", @"\d+");
        if (!numero.Success || !int.TryParse(numero.Value, out var cm) || cm <= 0) return null;

        return cm switch
        {
            <= 20 => new(cm, "chin-length bob", "at the chin",
                "Keep the tips above the shoulders.", "Altura do queixo"),
            <= 30 => new(cm, "short chin-to-shoulder-length bob", "between the chin and the top of the shoulders",
                "Stop every hair tip at or above the shoulder line. No hair may extend to the chest or cover the upper chest.",
                "Entre o queixo e os ombros"),
            <= 42 => new(cm, "collarbone-length lob", "at the collarbones, close to the shoulders and above the chest",
                "Keep the ends above chest level.", "Próximo aos ombros e às clavículas"),
            <= 50 => new(cm, "chest-length hair", "at the chest in front or the upper back behind",
                "Keep the tips above the lower chest and the waist.", "Altura do peito"),
            <= 60 => new(cm, "below-chest-length hair", "just below the chest in front or at mid-back behind",
                "Keep the tips above the waist.", "Abaixo do peito e no meio das costas"),
            <= 70 => new(cm, "lower-back-length hair", "near the navel in front or at the lower back behind, above the waist",
                "Keep the tips above the hips.", "Parte baixa das costas"),
            <= 80 => new(cm, "waist-length hair", "at the waistline",
                "Keep the tips above the hips.", "Altura da cintura"),
            <= 90 => new(cm, "below-waist-length hair", "just below the waistline near the upper hips",
                "Keep the tips above the thighs.", "Abaixo da cintura, próximo ao quadril"),
            _ => new(cm, "extra-long hair", "below the upper hips in proportion to the requested length",
                "Keep the requested length proportional to the person.", "Abaixo do quadril")
        };
    }
}
