namespace SimuladorMegaHair.Domain.DTOs;

public sealed class RegrasExperience
{
    public bool EnviarOrcamentoAutomaticamente { get; set; } = true;
    public bool Promocao { get; set; }
    public int Dias { get; set; } = 30;
    public int Horas { get; set; } = 72;
}
public sealed class PacoteExperience
{
    public int Codigo { get; set; }
    public string Nome { get; set; } = "";
    public decimal Preco { get; set; }
    public int Quantidade { get; set; }
    public bool Ativo { get; set; }
    public bool Promocao { get; set; }
}
public sealed record EntradaExperience(string Nome, string Whatsapp, string Origem, bool Aceite);
public sealed record LinkExperience(string Origem, int Dias, int Limite);
public sealed record Convite(string Token, string Origem, DateTime Expira, int Limite, int Usos, bool Revogado);
public sealed record Atendimento(Guid Id, Guid Simulacao, string Nome, string Whatsapp, string Origem,
    DateTime Solicitado, DateTime? Enviado, decimal? Valor, bool Agenda, DateTime? Contratado, decimal? Desconto,
    decimal Beneficio, DateTime? Validade, bool Manual);
public sealed record Decisao(decimal? Valor, bool AplicarCredito);
public sealed record VisualExperience(Guid Id, DateTime Expira, Guid? Protocolo, decimal? Valor, bool Agenda);
public sealed record Compartilhar(bool Autorizado);
public sealed record ContaExperience(string Nome, int Saldo, decimal Beneficio, DateTime? Validade);
