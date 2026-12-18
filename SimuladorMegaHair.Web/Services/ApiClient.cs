using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using SimuladorMegaHair.Domain.DTOs;
using SimuladorMegaHair.Domain.Entities;
using SimuladorMegaHair.Domain.Models;

namespace SimuladorMegaHair.Web.Services;

/// <summary>
/// Cliente HTTP para o backend. O JWT é copiado para cada HttpRequestMessage
/// no momento do envio. Isso evita manter AuthTokenStore scoped dentro de um
/// DelegatingHandler reutilizado pelo IHttpClientFactory entre circuitos.
/// </summary>
public partial class ApiClient
{
    private readonly HttpClient _http;
    private readonly AuthTokenStore _tokenStore;

    public ApiClient(HttpClient http, AuthTokenStore tokenStore)
    {
        _http = http;
        _tokenStore = tokenStore;
    }

    public Uri? BaseAddress => _http.BaseAddress;

    public sealed record AcessosEquipe(bool Comercial, bool Tabela, bool Saloes);
    public sealed record DestinoSalao(string Url);
    public async Task<AcessosEquipe> AcessosAsync()
    {
        using var resposta = await EnviarAutorizadaAsync(HttpMethod.Get, "api/equipe/acessos", cancellationToken: default);
        resposta.EnsureSuccessStatusCode();
        return await resposta.Content.ReadFromJsonAsync<AcessosEquipe>() ?? throw new InvalidDataException();
    }

    public Task<DestinoSalao?> ParceiroAsync(string codigo) =>
        _http.GetFromJsonAsync<DestinoSalao>("api/parceiros/" + Uri.EscapeDataString(codigo));

    public sealed record ListaSaloes(CadastroSalao[] Itens, int Total);

    public async Task<ListaSaloes> ListarSaloesAsync(int pagina, CancellationToken ct)
    {
        using var resposta = await EnviarAutorizadaAsync(HttpMethod.Get,
            $"api/admin/saloes?pagina={pagina}", cancellationToken: ct);
        await GarantirSucessoAsync(resposta, "Não foi possível carregar os salões.");
        return await resposta.Content.ReadFromJsonAsync<ListaSaloes>(cancellationToken: ct)
            ?? throw new JsonException("Resposta inválida.");
    }

    public async Task SalvarSalaoAsync(CadastroSalao cadastro, CancellationToken ct)
    {
        var criar = cadastro.Id == Guid.Empty;
        using var resposta = await EnviarAutorizadaAsync(criar ? HttpMethod.Post : HttpMethod.Put,
            criar ? "api/admin/saloes" : $"api/admin/saloes/{cadastro.Id}", JsonContent.Create(cadastro), ct);
        await GarantirSucessoAsync(resposta, "Não foi possível salvar o salão.");
    }


    /// <summary>Login anônimo contra POST /api/auth/login.</summary>
    public async Task<LoginResponse?> LoginAsync(string email, string senha)
    {
        var response = await _http.PostAsJsonAsync("api/auth/login",
            new LoginRequest { Email = email, Senha = senha });

        if (!response.IsSuccessStatusCode)
            return null;

        return await response.Content.ReadFromJsonAsync<LoginResponse>();
    }

    public async Task<string> UploadFotoAsync(
        byte[] bytes,
        string nomeArquivo,
        CancellationToken cancellationToken = default)
    {
        using var form = new MultipartFormDataContent();
        using var content = new ByteArrayContent(bytes);
        // Detecta o tipo real da imagem; celulares podem enviar JPEG ou WebP.
        var tipo = bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF
            ? "image/jpeg"
            : bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47
                ? "image/png"
                : bytes.Length >= 12 && bytes[0] == (byte)'R' && bytes[1] == (byte)'I' && bytes[2] == (byte)'F'
                    && bytes[3] == (byte)'F' && bytes[8] == (byte)'W' && bytes[9] == (byte)'E'
                    && bytes[10] == (byte)'B' && bytes[11] == (byte)'P'
                    ? "image/webp"
                    : throw new InvalidOperationException("Formato de foto inválido. Envie uma imagem JPEG, PNG ou WebP.");
        content.Headers.ContentType = new MediaTypeHeaderValue(tipo);
        form.Add(content, "file", nomeArquivo);

        using var request = CriarRequisicao(HttpMethod.Post, "api/simulacoes/upload");
        request.Content = form;
        using var response = await _http.SendAsync(request, cancellationToken);
        await GarantirSucessoAsync(response, "Não foi possível enviar a foto. Tente outra imagem.");

        var caminho = await response.Content.ReadAsStringAsync(cancellationToken);
        return caminho.Trim('"');
    }

    public sealed record PreviaOrcamento(bool Ativo, decimal? ValorTotal);

    public async Task<PreviaOrcamento> ConsultarPreviaOrcamentoAsync(
        string metodo, int? quantidadeGramas, string origem, Dictionary<string, int> extras, CancellationToken ct)
    {
        try
        {
            using var resposta = await _http.PostAsJsonAsync("api/simulacoes/previa-orcamento",
                new { metodo, quantidadeGramas, origem, extras }, ct);
            if (resposta.IsSuccessStatusCode)
                return await resposta.Content.ReadFromJsonAsync<PreviaOrcamento>(cancellationToken: ct)
                    ?? new(false, null);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException) { }

        return new(false, null);
    }

    public sealed record OpcaoOrcamento(string Id, string Nome, string Calculo, decimal? Valor);
    public sealed record OpcoesOrcamento(OpcaoOrcamento[] Origens, string[] Metodos, OpcaoOrcamento[] Extras, string[] SobConsulta);
    public sealed class ItemOrcamento
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Nome { get; set; } = "";
        public string Grupo { get; set; } = "incluso";
        public string Calculo { get; set; } = "fixo";
        public decimal Valor { get; set; }
        public int Quantidade { get; set; } = 1;
    }
    public sealed class TabelaOrcamento
    {
        public bool MostrarAntes { get; set; }
        public List<ItemOrcamento> Itens { get; set; } = new();
    }
    public sealed record EstadoOrcamento(TabelaOrcamento Tabela, DateTimeOffset? Atualizado, bool Sincronizado);

    public async Task<OpcoesOrcamento?> ObterOpcoesOrcamentoAsync(CancellationToken ct)
    {
        try { return await _http.GetFromJsonAsync<OpcoesOrcamento>("api/orcamento/opcoes", ct); }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException) { return null; }
    }

    public async Task<EstadoOrcamento?> ObterOrcamentoAsync(CancellationToken ct)
    {
        using var resposta = await EnviarAutorizadaAsync(HttpMethod.Get, "api/orcamento", cancellationToken: ct);
        resposta.EnsureSuccessStatusCode();
        return await resposta.Content.ReadFromJsonAsync<EstadoOrcamento>(cancellationToken: ct);
    }

    public async Task SalvarOrcamentoAsync(TabelaOrcamento tabela, CancellationToken ct)
    {
        using var resposta = await EnviarAutorizadaAsync(HttpMethod.Put, "api/orcamento", JsonContent.Create(tabela), ct);
        resposta.EnsureSuccessStatusCode();
    }

    public sealed class ConfiguracaoPiloto
    {
        public bool PublicoAtivo { get; set; }
        public int LimiteDiario { get; set; }
        public decimal Preco { get; set; }
        public int Quantidade { get; set; }
        public decimal CustoIa { get; set; }
    }

    public sealed record IndicadoresPiloto(int GratuitasHoje, long PacotesLiberados, decimal ReceitaPix,
        long CreditosDisponiveis, long GeracoesPublicasHoje, long GeracoesEquipeHoje,
        decimal CustoPublicoHoje, decimal CustoEquipeHoje, long CliquesHoje);

    public sealed record EstadoPiloto(bool CreditosAtivos, ConfiguracaoPiloto Configuracao, IndicadoresPiloto Indicadores);

    public async Task<EstadoPiloto?> ObterPainelPilotoAsync(CancellationToken ct)
    {
        using var resposta = await EnviarAutorizadaAsync(HttpMethod.Get, "api/piloto", cancellationToken: ct);
        resposta.EnsureSuccessStatusCode();
        return await resposta.Content.ReadFromJsonAsync<EstadoPiloto>(cancellationToken: ct);
    }

    public async Task SalvarPainelPilotoAsync(ConfiguracaoPiloto valores, CancellationToken ct)
    {
        using var resposta = await EnviarAutorizadaAsync(HttpMethod.Put, "api/piloto", JsonContent.Create(valores), ct);
        resposta.EnsureSuccessStatusCode();
    }

    public async Task RegistrarCliqueWhatsAppAsync(Guid simulacaoId)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        try
        {
            using var resposta = await _http.PostAsync($"api/piloto/whatsapp/{simulacaoId}", null, timeout.Token);
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException) { }
    }

    public sealed record OfertaPix(bool Ativo, decimal Preco, int Quantidade, int? Pacote=null);
    public sealed record CarteiraPixRecuperada(int Saldo, Guid? Pedido);
    public sealed record EstadoPix(string? Status, string? CopiaECola, string? Qr, decimal? Preco, int? Quantidade);

    public Task<OfertaPix?> ObterOfertaPixAsync(CancellationToken ct) =>
        _http.GetFromJsonAsync<OfertaPix>("api/creditos/oferta", ct);

    public async Task<EstadoPix?> ConsultarPixAsync(
        string carteira, Guid pedido, string? email, string? cpf, OfertaPix? oferta, CancellationToken ct, bool local = false)
    {
        var criando = email is not null;
        using var req = CriarRequisicao(criando ? HttpMethod.Post : HttpMethod.Get,
            criando ? "api/creditos/pix" : $"api/creditos/pix/{pedido}" + (local ? "?local=true" : ""));
        req.Headers.Add("X-Simulador-Carteira", carteira);
        if (criando) req.Content = JsonContent.Create(new
        {
            pedidoId = pedido, email, cpf, precoConfirmado = oferta?.Preco, quantidadeConfirmada = oferta?.Quantidade, pacote = oferta?.Pacote
        });
        using var resposta = await _http.SendAsync(req, ct);
        if (resposta.StatusCode == HttpStatusCode.Conflict)
        {
            var nova = await resposta.Content.ReadFromJsonAsync<OfertaPix>(cancellationToken: ct);
            if (nova is not null) throw new OfertaPixAlteradaException(nova with { Ativo = true, Pacote=oferta?.Pacote });
        }
        resposta.EnsureSuccessStatusCode();
        if (resposta.StatusCode == HttpStatusCode.NoContent) return null;
        return await resposta.Content.ReadFromJsonAsync<EstadoPix>(cancellationToken: ct);
    }

    public sealed class OfertaPixAlteradaException(OfertaPix oferta) : Exception
    {
        public OfertaPix Oferta { get; } = oferta;
    }

    public async Task<CarteiraPixRecuperada?> RecuperarPixAsync(string carteira, CancellationToken ct)
    {
        using var req = CriarRequisicao(HttpMethod.Get, "api/creditos/carteira");
        req.Headers.Add("X-Simulador-Carteira", carteira);
        using var resposta = await _http.SendAsync(req, ct);
        if (resposta.StatusCode == HttpStatusCode.NotFound) return null;
        resposta.EnsureSuccessStatusCode();
        return await resposta.Content.ReadFromJsonAsync<CarteiraPixRecuperada>(cancellationToken: ct);
    }

    public async Task<SimulacaoResponse?> CriarSimulacaoAsync(
        CriarSimulacaoRequest request,
        CancellationToken cancellationToken = default, string? carteira = null, bool online=false)
    {
        using var mensagem = CriarRequisicao(HttpMethod.Post, "api/simulacoes");
        if(online) { mensagem.Headers.Authorization=null; mensagem.Headers.Add("X-Experience","online"); }
        mensagem.Content = JsonContent.Create(request);
        if (!string.IsNullOrEmpty(carteira)) mensagem.Headers.Add("X-Simulador-Carteira", carteira);
        using var response = await _http.SendAsync(mensagem, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var corpo = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException(
                $"API {(int)response.StatusCode}: {corpo}", null, response.StatusCode);
        }

        var resultado = await response.Content.ReadFromJsonAsync<SimulacaoResponse>(cancellationToken: cancellationToken);
        return PrepararMidia(resultado);
    }

    public async Task<SimulacaoResponse?> AjustarVolumeAsync(
        Guid simulacaoId,
        AjustarVolumeRequest request,
        CancellationToken cancellationToken = default)
    {
        using var httpRequest = CriarRequisicao(HttpMethod.Post, $"api/simulacoes/{simulacaoId}/volume");
        httpRequest.Content = JsonContent.Create(request);
        using var response = await _http.SendAsync(httpRequest, cancellationToken);
        await GarantirSucessoAsync(response, "Não foi possível ajustar o volume da simulação.");
        var resultado = await response.Content.ReadFromJsonAsync<SimulacaoResponse>(cancellationToken: cancellationToken);
        return PrepararMidia(resultado);
    }

    private static SimulacaoResponse? PrepararMidia(SimulacaoResponse? resultado)
    {
        if (resultado is not null)
        {
            resultado.FotoOriginalUrl = MidiaSimulacao.ParaNavegador(resultado.FotoOriginalUrl) ?? string.Empty;
            resultado.FotoResultadoUrl = MidiaSimulacao.ParaNavegador(resultado.FotoResultadoUrl) ?? string.Empty;
        }
        return resultado;
    }

    public async Task<LinksMidiaSimulacao?> RenovarLinksSimulacaoAsync(Guid id, string? urlResultado, CancellationToken ct = default)
    {
        if (!Uri.TryCreate(urlResultado, UriKind.RelativeOrAbsolute, out var url))
            return null;
        var query = url.IsAbsoluteUri ? url.Query : urlResultado?.Split('?', 2).Skip(1).FirstOrDefault();
        if (string.IsNullOrWhiteSpace(query)) return null;
        var parametros = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(query);
        if (!long.TryParse(parametros["exp"].ToString(), out var exp) ||
            !System.Text.RegularExpressions.Regex.IsMatch(parametros["sig"].ToString(), @"\A[A-Za-z0-9_-]{43}\z"))
            return null;
        using var prazo = CancellationTokenSource.CreateLinkedTokenSource(ct);
        prazo.CancelAfter(TimeSpan.FromSeconds(10));
        using var response = await EnviarAutorizadaAsync(HttpMethod.Post,
            $"api/simulacoes/{id}/renovar-midia",
            JsonContent.Create(new ProvaMidiaSimulacao(exp, parametros["sig"].ToString())), prazo.Token);
        await GarantirSucessoAsync(response, "Não foi possível atualizar os links das fotos.");
        var links = await response.Content.ReadFromJsonAsync<LinksMidiaSimulacao>(cancellationToken: prazo.Token);
        var original = MidiaSimulacao.ParaNavegador(links?.FotoOriginalUrl);
        var resultado = MidiaSimulacao.ParaNavegador(links?.FotoResultadoUrl);
        return original is null || resultado is null ? null : new LinksMidiaSimulacao(original, resultado);
    }

    public async Task<List<SimulacaoResponse>> GetHistoricoAsync(
        string? fotoOriginalPath = null,
        CancellationToken cancellationToken = default)
    {
        var url = "api/simulacoes/historico";
        if (!string.IsNullOrWhiteSpace(fotoOriginalPath))
            url += $"?fotoOriginalPath={Uri.EscapeDataString(fotoOriginalPath)}";

        using var response = await EnviarAutorizadaAsync(HttpMethod.Get, url, cancellationToken: cancellationToken);
        await GarantirSucessoAsync(response, "Não foi possível carregar o histórico.");
        var historico = await response.Content.ReadFromJsonAsync<List<SimulacaoResponse>>(cancellationToken: cancellationToken) ?? new();
        foreach (var item in historico)
            PrepararMidia(item);
        return historico;
    }

    public async Task<List<ClienteResponse>> BuscarClientesAsync(
        string? busca = null,
        CancellationToken cancellationToken = default)
    {
        var url = "api/clientes";
        if (!string.IsNullOrWhiteSpace(busca))
            url += $"?busca={Uri.EscapeDataString(busca)}";

        using var response = await EnviarAutorizadaAsync(HttpMethod.Get, url, cancellationToken: cancellationToken);
        await GarantirSucessoAsync(response, "Não foi possível carregar os clientes.");
        return await response.Content.ReadFromJsonAsync<List<ClienteResponse>>(cancellationToken: cancellationToken) ?? new();
    }

    public async Task<ClienteDetalheResponse?> ObterClienteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        using var response = await EnviarAutorizadaAsync(HttpMethod.Get, $"api/clientes/{id}", cancellationToken: cancellationToken);
        await GarantirSucessoAsync(response, "Não foi possível carregar o cliente.");
        var cliente = await response.Content.ReadFromJsonAsync<ClienteDetalheResponse>(cancellationToken: cancellationToken);
        if (cliente?.Simulacoes is not null)
            foreach (var simulacao in cliente.Simulacoes)
                PrepararMidia(simulacao);
        return cliente;
    }

    public async Task<ClienteResponse?> CriarClienteAsync(
        CriarClienteRequest request,
        CancellationToken cancellationToken = default)
    {
        using var httpRequest = CriarRequisicao(HttpMethod.Post, "api/clientes");
        httpRequest.Content = JsonContent.Create(request);
        using var response = await _http.SendAsync(httpRequest, cancellationToken);
        await GarantirSucessoAsync(response, "Não foi possível criar o cliente.");
        return await response.Content.ReadFromJsonAsync<ClienteResponse>(cancellationToken: cancellationToken);
    }

    public async Task<ClienteResponse?> AtualizarClienteAsync(
        Guid id,
        AtualizarClienteRequest request,
        CancellationToken cancellationToken = default)
    {
        using var httpRequest = CriarRequisicao(HttpMethod.Put, $"api/clientes/{id}");
        httpRequest.Content = JsonContent.Create(request);
        using var response = await _http.SendAsync(httpRequest, cancellationToken);
        await GarantirSucessoAsync(response, "Não foi possível atualizar o cliente.");
        return await response.Content.ReadFromJsonAsync<ClienteResponse>(cancellationToken: cancellationToken);
    }

    public async Task<List<CatalogoItem>> GetCatalogoAsync(
        string? cor = null,
        string? comprimento = null,
        string? tipoCabelo = null,
        CancellationToken cancellationToken = default)
    {
        var query = new List<string>();
        if (!string.IsNullOrWhiteSpace(cor)) query.Add($"cor={Uri.EscapeDataString(cor)}");
        if (!string.IsNullOrWhiteSpace(comprimento)) query.Add($"comprimento={Uri.EscapeDataString(comprimento)}");
        if (!string.IsNullOrWhiteSpace(tipoCabelo)) query.Add($"tipoCabelo={Uri.EscapeDataString(tipoCabelo)}");

        var url = "api/catalogo" + (query.Count > 0 ? "?" + string.Join("&", query) : "");
        using var response = await EnviarAutorizadaAsync(HttpMethod.Get, url, cancellationToken: cancellationToken);
        await GarantirSucessoAsync(response, "Não foi possível carregar o catálogo.");
        return await response.Content.ReadFromJsonAsync<List<CatalogoItem>>(cancellationToken: cancellationToken) ?? new();
    }

    private HttpRequestMessage CriarRequisicao(HttpMethod method, string url)
    {
        var request = new HttpRequestMessage(method, url);
        // O servidor é a autoridade final sobre expiração/validade do JWT.
        // Não bloqueie o header por uma divergência local de DateTime após
        // restauração do Local Storage; sem o header a API responde 401 antes
        // de poder validar o token real.
        if (!string.IsNullOrWhiteSpace(_tokenStore.Token))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _tokenStore.Token);
        return request;
    }

    private Task<HttpResponseMessage> EnviarAutorizadaAsync(
        HttpMethod method,
        string url,
        HttpContent? content = null,
        CancellationToken cancellationToken = default)
    {
        var request = CriarRequisicao(method, url);
        request.Content = content;
        return EnviarETransferirPosseAsync(request, cancellationToken);
    }

    private async Task<HttpResponseMessage> EnviarETransferirPosseAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        using (request)
            return await _http.SendAsync(request, cancellationToken);
    }

    private static async Task GarantirSucessoAsync(HttpResponseMessage response, string fallback)
    {
        if (response.IsSuccessStatusCode)
            return;

        var corpo = await response.Content.ReadAsStringAsync();
        throw new HttpRequestException(
            ExtrairMensagem(corpo, response.StatusCode, fallback),
            inner: null,
            statusCode: response.StatusCode);
    }

    internal static string ExtrairMensagem(string? corpo, HttpStatusCode status, string fallback)
    {
        var doJson = TentarLerErroJson(corpo);
        if (!string.IsNullOrWhiteSpace(doJson) && !PareceErroTecnico(doJson))
            return doJson.Trim();

        if (!string.IsNullOrWhiteSpace(corpo)
            && corpo.Length < 180
            && !corpo.TrimStart().StartsWith('{')
            && !PareceErroTecnico(corpo))
            return corpo.Trim('"');

        return status switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                => "Sua sessão expirou ou não está autenticada. Entre novamente para continuar.",
            HttpStatusCode.RequestTimeout or HttpStatusCode.GatewayTimeout
                => "A simulação está demorando mais do que o esperado. Tente novamente.",
            _ => fallback
        };
    }

    private static string? TentarLerErroJson(string? corpo)
    {
        if (string.IsNullOrWhiteSpace(corpo))
            return null;

        try
        {
            using var doc = JsonDocument.Parse(corpo);
            if (doc.RootElement.TryGetProperty("erro", out var erro))
                return erro.GetString();
        }
        catch (JsonException)
        {
            // corpo não é JSON
        }

        return null;
    }

    private static bool PareceErroTecnico(string texto)
    {
        return texto.Contains("Exception", StringComparison.OrdinalIgnoreCase)
            || texto.Contains("Internal Server", StringComparison.OrdinalIgnoreCase)
            || texto.Contains("status code", StringComparison.OrdinalIgnoreCase)
            || texto.Contains("Replicate", StringComparison.OrdinalIgnoreCase)
            || texto.Contains("NullReference", StringComparison.OrdinalIgnoreCase)
            || texto.Contains("connection", StringComparison.OrdinalIgnoreCase)
            || texto.Contains("socket", StringComparison.OrdinalIgnoreCase)
            || texto.Contains("failed to fetch", StringComparison.OrdinalIgnoreCase)
            || texto.Contains("name or service", StringComparison.OrdinalIgnoreCase);
    }

    internal static string MensagemAmigavel(Exception ex, string fallback, Uri? apiBaseAddress = null)
    {
        if (ex is TaskCanceledException)
            return $"A API não respondeu a tempo em {apiBaseAddress?.ToString().TrimEnd('/') ?? "https://api-simulador.tatimegahair.com.br/"}. Confirme se ela está em execução e tente novamente.";

        if (ex is HttpRequestException httpEx)
        {
            if (httpEx.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return httpEx.Message;

            if (httpEx.StatusCode == HttpStatusCode.MethodNotAllowed)
                return "O upload precisa ser enviado pelo simulador usando POST. Não abra o endpoint de upload diretamente no navegador.";

            if (httpEx.StatusCode is not null && (int)httpEx.StatusCode.Value >= 400 && (int)httpEx.StatusCode.Value < 500)
                return httpEx.Message;

            return $"Não foi possível conectar à API em {apiBaseAddress?.ToString().TrimEnd('/') ?? "https://api-simulador.tatimegahair.com.br/"}. Inicie o SimuladorMegaHair.Api e tente novamente.";
        }

        var mensagem = ex.Message?.Trim();
        return !string.IsNullOrWhiteSpace(mensagem) && !PareceErroTecnico(mensagem)
            ? mensagem
            : fallback;
    }
}
