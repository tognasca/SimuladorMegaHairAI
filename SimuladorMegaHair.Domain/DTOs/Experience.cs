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
public sealed record LinkExperience(string Origem, int Dias, int Limite, int Bonus=0, int Percentual=0);
public sealed record Convite(string Token, string Origem, DateTime Expira, int Limite, int Usos, bool Revogado, int Bonus, int Percentual);
public sealed record Atendimento(Guid Id, Guid Simulacao, string Nome, string Whatsapp, string Origem,
    DateTime Solicitado, DateTime? Enviado, decimal? Valor, bool Agenda, DateTime? Contratado, decimal? Desconto,
    decimal Beneficio, DateTime? Validade, bool Manual,string? Etapa,string? Notas,string? Responsavel,DateTime? Proxima);
public sealed record Evolucao(string Etapa,string? Notas,DateTime? Proxima);
public sealed record Decisao(decimal? Valor, bool AplicarCredito);
public sealed record VisualExperience(Guid Id, DateTime Expira, Guid? Protocolo, decimal? Valor, bool Agenda);
public sealed record ResumoCampanha(string Origem,long Clientes,long Pacotes,decimal ReceitaPix,long Simulacoes,
    long Orcamentos,long Enviados,long Agendas,long Contratos,decimal Servicos,decimal Descontos);
public sealed record IntegracoesExperience(bool Pix,bool Webhook,bool Eventos,bool PrecoRemoto,bool IA,
    int PorProfissional,int PorSalao,decimal TetoDiario,decimal Taxa,decimal Margem);
public sealed record CodigoTemporario(string Codigo);
public sealed record Compartilhar(bool Autorizado);
public sealed record ContaExperience(string Nome, string Whatsapp, int Saldo, decimal Beneficio, DateTime? Validade);
