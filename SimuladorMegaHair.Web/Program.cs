using SimuladorMegaHair.Web.Components;
using SimuladorMegaHair.Web.Services;

var builder = WebApplication.CreateBuilder(args);

// ── Razor Components (Blazor Server) ────────────────────────────
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// ── Autenticação (JWT contra a Api, ponte com o Blazor) ─────────
// Sem isso, não existia login nenhum no Web: qualquer pessoa abria
// direto em "/" e ia parar em "Nova Simulação" sem autenticar, e o
// ApiClient nunca mandava Authorization — todo 401/403 da Api virava
// um "Response status code does not indicate success" genérico.
builder.Services.AddScoped<AuthTokenStore>();
builder.Services.AddScoped<Microsoft.AspNetCore.Components.Authorization.AuthenticationStateProvider, JwtAuthStateProvider>();
builder.Services.AddAuthorizationCore();
builder.Services.AddCascadingAuthenticationState();

// ⚠️ Limite de tamanho de mensagem do SignalR (canal em tempo real do
// Blazor Server). O padrão é pequeno (~32 KB) — insuficiente para uma
// foto capturada pela câmera, que some no JS interop como uma string
// base64 de vários MB. Sem aumentar isso, o circuito é derrubado à
// força assim que a foto tenta trafegar (sintoma: "Connection closed
// with an error" logo após clicar em "Tirar foto").
builder.Services.AddSignalR(options =>
{
    options.MaximumReceiveMessageSize = 15 * 1024 * 1024; // 15 MB
});

// ── Cliente HTTP para o backend (SimuladorMegaHair.Api) ─────────
// O endereço vem de appsettings.json (seção "Api:BaseUrl") — configure
// para o IP da máquina que roda a API na rede do salão, ex:
// "http://192.168.1.100:5185/". Igual ao app MAUI, TODOS os
// dispositivos (TV, tablets, iPad, celulares) devem apontar para o
// MESMO endereço, para compartilhar clientes/catálogo/histórico.
var apiBaseUrl = new Uri(builder.Configuration["Api:BaseUrl"] ?? "https://api-simulador.tatimegahair.com.br/");
builder.Services.AddHttpClient<ApiClient>(client =>
{
    client.BaseAddress = apiBaseUrl;
    client.Timeout = TimeSpan.FromMinutes(10);
});

builder.Services.AddHttpClient(MidiaSimulacao.Cliente, client =>
{
    client.BaseAddress = apiBaseUrl;
    client.Timeout = TimeSpan.FromSeconds(15);
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    AllowAutoRedirect = false,
    UseCookies = false
});

builder.Services.AddSingleton<SalaoTv>();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

// ⚠️ HTTPS não é opcional aqui: a captura de foto pelo navegador
// (getUserMedia, usada no iPad/Safari e em qualquer navegador moderno)
// só funciona em "contexto seguro" — HTTPS ou localhost. Sem isso, o
// botão de câmera simplesmente não vai aparecer/funcionar no iPad.
// Ver Properties/launchSettings.json e README de deploy para gerar/
// confiar o certificado local em cada dispositivo do salão.
// O endereço curto da Tati abre a TV no mesmo host que atende o tablet.
app.Use(async (context, next) =>
{
    if (context.Request.Host.Host.Equals("tv.tatimegahair.com.br", StringComparison.OrdinalIgnoreCase)
        && context.Request.Path == "/"
        && (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method)))
    {
        context.Response.Redirect("https://simulador.tatimegahair.com.br/tv");
        return;
    }

    await next(context);
});

app.UseHttpsRedirection();

app.UseStaticFiles();
app.UseAntiforgery();

app.MapGet("/health/live", () => Results.NoContent());

app.MapGet("/midia-simulacao/{pasta}/{arquivo}", MidiaSimulacao.EntregarAsync);

app.MapGet("/tv", () => Results.Redirect("/salao-tv.html"));
app.MapPost("/salao-tv/sessao", (SalaoTv tv, HttpContext context) =>
{
    context.Response.Headers.CacheControl = "no-store";
    var sessao = tv.Criar();
    return sessao is null ? Results.StatusCode(429) : Results.Ok(sessao);
});
app.MapGet("/salao-tv/tela", (SalaoTv tv, HttpContext context) =>
{
    context.Response.Headers.CacheControl = "no-store";
    var tela = tv.Ler(context.Request.Headers["X-Salao-TV"].ToString());
    if (tela is null) return Results.NotFound();
    var etag = '"' + tela.Revisao + '"';
    context.Response.Headers.ETag = etag;
    return context.Request.Headers.IfNoneMatch.ToString() == etag
        ? Results.StatusCode(304)
        : Results.Ok(tela.Tela);
});

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
