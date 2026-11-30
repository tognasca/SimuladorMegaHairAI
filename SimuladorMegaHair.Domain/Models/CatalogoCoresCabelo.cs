using System.Globalization;
using System.Text;

namespace SimuladorMegaHair.Domain.Models;

public sealed record CorCabelo(
    string Nome, string Familia, string Escuro, string Base, string Claro,
    string Descricao, bool Iluminado, bool Quente);

public static class CatalogoCoresCabelo
{
    public static IReadOnlyList<CorCabelo> Opcoes { get; } = Array.AsReadOnly<CorCabelo>(
    [
        new("Preto", "Castanhos", "#0F0B0A", "#241A17", "#4A3A34", "natural jet black", false, false),
        new("Castanho Escuro", "Castanhos", "#2A170F", "#4A2C20", "#7A4A35", "dark chestnut brown", false, false),
        new("Castanho Claro", "Castanhos", "#5A3622", "#81543A", "#B27A55", "light chestnut brown", false, false),
        new("Chocolate", "Castanhos", "#321C17", "#653B2C", "#976145", "rich warm chocolate brown with subtle cocoa and golden reflections", false, true),
        new("Morena Expresso", "Castanhos", "#1E1410", "#38251E", "#664638", "deep espresso brown, close to black, with a subtle natural brown sheen", false, false),
        new("Loiro Escuro", "Loiros", "#7A5528", "#A47745", "#D2A56B", "dark blonde with soft ash-brown undertones", false, false),
        new("Loiro Médio", "Loiros", "#9A7433", "#C39A5A", "#E8C88C", "medium natural blonde with a warm golden-beige tone, darker than platinum", false, true),
        new("Loiro Claro", "Loiros", "#BF9A55", "#E4C98C", "#F7E6BD", "light blonde with a soft neutral tone", false, false),
        new("Loiro Platinado", "Loiros", "#C9BFA8", "#EDE6D6", "#FBF7EC", "icy platinum blonde", false, false),
        new("Loiro Mel", "Loiros", "#805025", "#C49149", "#E8BD77", "warm honey blonde with soft amber and golden undertones", false, true),
        new("Loiro Dourado", "Loiros", "#9C6D28", "#D7AE55", "#F0D78C", "luminous warm golden blonde with rich golden reflections", false, true),
        new("Loiro Perolado", "Loiros", "#AAA6AE", "#D9D5E2", "#F3F0F8", "very light cool pearl blonde with soft silver and pearlescent reflections", false, false),
        new("Loiro Acinzentado", "Loiros", "#78726D", "#ABA49A", "#D6D1C9", "cool ash blonde with muted smoky beige and silver undertones", false, false),
        new("Loiro Bege", "Loiros", "#97815F", "#C7B28D", "#E9DEC6", "soft neutral beige blonde balancing cool and warm undertones", false, false),
        new("Loiro Amanteigado", "Loiros", "#AC8B55", "#E1C887", "#F6E7BB", "light creamy buttery blonde with a soft warm golden undertone", false, true),
        new("Loiro Champagne", "Loiros", "#B09A76", "#D9C8A7", "#F1E7D3", "light champagne blonde with balanced pale gold and subtle pearly reflections", false, true),
        new("Loiro Avelã", "Loiros", "#725038", "#A67B50", "#CFAD7D", "hazelnut blonde with a light brown base and soft warm golden-beige reflections", false, true),
        new("Loiro Acobreado", "Loiros", "#8A482A", "#C67F4D", "#E6B27E", "copper blonde with warm copper and golden reflections", false, true),
        new("Loiro Ombreado", "Iluminados", "#38251A", "#A17646", "#EDD1A0", "blonde ombre with dark natural roots gradually blending through the mid-lengths into lighter blonde ends", true, true),
        new("Morena Iluminada", "Iluminados", "#352217", "#87603F", "#C99A62", "dark brunette base with softly blended caramel balayage highlights, retaining depth at the roots", true, true),
        new("Morena Iluminada Mel", "Iluminados", "#3A2418", "#9E6E39", "#DCB36D", "brunette base with soft warm honey-gold balayage highlights and brighter face-framing strands", true, true),
        new("Morena Iluminada Caramelo", "Iluminados", "#3A241A", "#A36B3D", "#D8A269", "brunette base with warm caramel balayage highlights, blending golden brown and soft amber tones", true, true),
        new("Morena Iluminada Avelã", "Iluminados", "#33231C", "#805B3F", "#B48D61", "dark brunette base with subtle warm hazelnut-brown highlights, darker than caramel", true, true),
        new("Morena Iluminada Cobre", "Iluminados", "#38201A", "#974C2E", "#D48754", "brunette base with distinct copper balayage highlights and warm reddish-gold reflections", true, true),
        new("Morena Iluminada Café", "Iluminados", "#211711", "#51372A", "#866044", "deep coffee-brown base with delicate lighter coffee-brown highlights and subtle tonal depth", true, false),
        new("Morena Iluminada Chocolate", "Iluminados", "#2F1D18", "#704432", "#A87550", "dark brunette base with soft warm chocolate-brown highlights and delicate golden reflections", true, true),
        new("Castanho + Cobre", "Iluminados", "#352119", "#925335", "#CA8758", "natural chestnut-brown base with delicate copper highlights distributed through the lengths", true, true),
        new("Ruivo", "Ruivos", "#6E2A1A", "#A74A32", "#D9805A", "vibrant natural copper red", false, true),
        new("Marrom Acobreado", "Ruivos", "#48261D", "#8C4A30", "#BB7752", "warm copper brown combining a brown base with rich reddish-copper and golden reflections", false, true),
        new("Vermelho Cereja", "Ruivos", "#391523", "#82263F", "#B74B60", "deep cool cherry red with rich burgundy undertones", false, false),
        new("Grisalho", "Grisalhos", "#7D7C77", "#AAA9A3", "#D8D7D1", "natural silver gray", false, false)
    ]);

    private static readonly Dictionary<string, CorCabelo> PorNome =
        Opcoes.ToDictionary(cor => Normalizar(cor.Nome));

    public static CorCabelo? Obter(string? nome)
    {
        var chave = Normalizar(nome).Replace("moreno iluminado", "morena iluminada", StringComparison.Ordinal);
        chave = chave switch
        {
            "loiro ombre" or "ombre hair" => "loiro ombreado",
            "loiro perola" => "loiro perolado",
            "loiro manteiga" => "loiro amanteigado",
            "morena iluminada expresso" => "morena expresso",
            _ => chave
        };
        return PorNome.GetValueOrDefault(chave);
    }

    public static string Distribuicao(string? nome)
    {
        var texto = Normalizar(nome);
        var iluminado = Obter(nome)?.Iluminado
            ?? (texto.Contains("iluminad") || texto.Contains("luzes") || texto.Contains("mechas")
                || texto.Contains("highlight") || texto.Contains("balayage") || texto.Contains("ombre"));
        return iluminado
            ? "Retain the darker base and roots with the requested placement of highlights or gradual transition toward the ends."
            : "Apply the selected shade consistently from roots to ends, retaining realistic strand reflections.";
    }

    private static string Normalizar(string? nome)
    {
        var texto = (nome ?? "").Trim().Normalize(NormalizationForm.FormD);
        var resultado = new StringBuilder(texto.Length);
        foreach (var caractere in texto)
            if (CharUnicodeInfo.GetUnicodeCategory(caractere) != UnicodeCategory.NonSpacingMark)
                resultado.Append(caractere);
        return resultado.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();
    }
}
