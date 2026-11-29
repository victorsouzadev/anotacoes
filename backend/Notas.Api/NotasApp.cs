using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Notas.Api.Auth;
using Notas.Api.Data;
using Notas.Api.Endpoints;
using Notas.Api.Services.Financas;
using Notas.Api.Services.Financas.Llm;
using Notas.Api.Services.Seguranca;
using Notas.Api.Services.Sites;

namespace Notas.Api;

/// <summary>Ganchos pra quem hospeda a API fora do servidor (a versão desktop).</summary>
public class NotasAppOptions
{
    /// <summary>Modo desktop: libera o login local (um usuário só, sem senha).</summary>
    public bool Desktop { get; set; }
    /// <summary>Pasta com o Angular compilado, servido pelo mesmo processo.</summary>
    public string? WebRoot { get; set; }
    /// <summary>Raiz do conteúdo; o desktop usa a pasta do programa, não a de onde foi aberto.</summary>
    public string? ContentRoot { get; set; }
    public Action<WebApplicationBuilder>? ConfigureBuilder { get; set; }
    /// <summary>Roda depois dos registros padrão: o que registrar aqui vence.</summary>
    public Action<IServiceCollection>? ConfigureServices { get; set; }
    public Action<WebApplication>? MapExtra { get; set; }
}

/// <summary>
/// A aplicação inteira, montada num lugar só: o servidor (Program) e a versão
/// desktop (que hospeda a API dentro do próprio programa) sobem a mesma coisa.
/// </summary>
public static class NotasApp
{
    /// <summary><c>data/db/notas.db</c> → <c>data/core/chaves</c>; qualquer outro banco (testes, desktop) → <c>&lt;banco&gt;.chaves</c>.</summary>
    internal static string PastaChavesPadrao(string banco)
    {
        var arq = Path.GetFullPath(banco);
        var dir = Path.GetDirectoryName(arq) ?? ".";
        return Path.GetFileName(dir) == "db" ? Path.Combine(dir, "..", "core", "chaves") : arq + ".chaves";
    }

    public static WebApplication Build(string[] args, NotasAppOptions? options = null)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, WebRootPath = options?.WebRoot, ContentRootPath = options?.ContentRoot });
        options?.ConfigureBuilder?.Invoke(builder);

        var jwtSecret = builder.Configuration["JWT_SECRET"]
            ?? throw new InvalidOperationException("Defina a variável de ambiente JWT_SECRET.");
        var connectionString = builder.Configuration.GetConnectionString("Db")
            ?? "Data Source=../../data/db/notas.db";
        // Spec 038: "Host=..." liga o Postgres do hub (schema nucleo pelo search_path do papel); o resto é arquivo SQLite.
        var postgres = Hub.Plugin.Dados.EhPostgres(connectionString);

        // No desktop o projeto inteiro (com as fotos) vai pro disco pela API local: lá o teto é maior.
        var maxBody = builder.Configuration.GetValue<long?>("Kestrel:MaxBodyBytes") ?? 10 * 1024 * 1024;
        builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = maxBody);

        // Chaves do núcleo (spec 030): por padrão em <pasta do banco>/../core/chaves.
        var opcoesChaves = builder.Configuration.GetSection(ChavesOptions.SectionName).Get<ChavesOptions>() ?? new ChavesOptions();
        var pastaChaves = builder.Configuration[$"{ChavesOptions.SectionName}:Chaves"] is { Length: > 0 } pc
            ? pc
            : postgres
                ? PastaChavesPadrao("../../data/db/notas.db")
                : PastaChavesPadrao(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(connectionString).DataSource);
        var chaves = new ChavesDeAssinatura(pastaChaves);
        var aceitarHs256Ate = opcoesChaves.AceitarHs256Ate?.ToUniversalTime() ?? DateTime.UtcNow.AddMinutes(15);
        builder.Services.AddSingleton(chaves);
        builder.Services.AddSingleton<SeloInterceptor>();
        builder.Services.AddDbContext<AppDbContext>((sp, o) => (postgres ? o.UseNpgsql(connectionString) : o.UseSqlite(connectionString))
            .AddInterceptors(sp.GetRequiredService<SeloInterceptor>()));
        builder.Services.AddSingleton<TokenService>();
        builder.Services.AddScoped<Notas.Api.Services.Auth.Aparelhos>(sp => new(
            sp.GetRequiredService<AppDbContext>(), sp.GetRequiredService<ChavesDeAssinatura>()));
        builder.Services.AddScoped<Notas.Api.Services.Auth.OAuthDoNucleo>(sp => new(
            sp.GetRequiredService<AppDbContext>(), sp.GetRequiredService<TokenService>(), sp.GetRequiredService<ChavesDeAssinatura>()));

        // Registro de plug-ins (spec 029): estado do deployer + health a cada 30 s.
        builder.Services.Configure<Notas.Api.Services.Plugins.PluginsOptions>(
            builder.Configuration.GetSection(Notas.Api.Services.Plugins.PluginsOptions.SectionName));
        builder.Services.AddHttpClient(nameof(Notas.Api.Services.Plugins.CacheDeHealth), c => c.Timeout = TimeSpan.FromSeconds(3));
        builder.Services.AddHostedService<Notas.Api.Services.Plugins.CacheDeHealth>();

        // Enums trafegam como string no JSON, em vez de índice numérico.
        builder.Services.ConfigureHttpJsonOptions(o =>
            o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

        // IA de cada usuário (Configurações → IA e /api/core/ia para os plug-ins com usaIa). A extração de lançamentos
        // fica aqui só para o botão "Testar" da tela de IA; a Finanças é o plug-in hub-financas desde a spec 035.
        builder.Services.Configure<AnthropicOptions>(builder.Configuration.GetSection(AnthropicOptions.SectionName));
        builder.Services.Configure<OpenRouterOptions>(builder.Configuration.GetSection(OpenRouterOptions.SectionName));
        builder.Services.Configure<FinancasOptions>(builder.Configuration.GetSection(FinancasOptions.SectionName));
        builder.Services.AddSingleton<FinancasClock>();

        // Provedor de LLM: OpenRouter (o único que lê imagem/PDF), Anthropic direto, ou o
        // extrator heurístico local. O usuário pode cadastrar a própria chave e o próprio
        // modelo em Configurações; as variáveis de ambiente abaixo valem como padrão do
        // servidor para quem não configurou nada.
        // Os clientes HTTP são nomeados porque a escolha do provedor deixou de acontecer
        // na subida do processo: cada requisição resolve a chave e o modelo do usuário
        // (ver LlmExtractorFactory), então o extrator é construído sob demanda.
        builder.Services.AddHttpClient(nameof(OpenRouterLlmExtractor), c =>
            c.Timeout = TimeSpan.FromSeconds(
                builder.Configuration.GetValue("OpenRouter:TimeoutComAnexosSegundos", 120) + 15));

        builder.Services.AddHttpClient(nameof(AnthropicLlmExtractor), c =>
            c.Timeout = TimeSpan.FromSeconds(
                Math.Clamp(builder.Configuration.GetValue("Anthropic:TimeoutSegundos", 20), 5, 120)));

        // Ferramenta "Publicar": ZIPs viram sites em <slug>.<domínio>. Os containers são
        // criados pelo serviço deployer (único com docker.sock); a API só fala HTTP com ele.
        builder.Services.Configure<SitesOptions>(builder.Configuration.GetSection(SitesOptions.SectionName));
        builder.Services.Configure<Notas.Api.Services.Sistema.SistemaOptions>(builder.Configuration.GetSection(Notas.Api.Services.Sistema.SistemaOptions.SectionName));
        builder.Services.AddSingleton<SitesArmazenamento>();
        builder.Services.AddSingleton<FilaSites>();
        builder.Services.AddScoped<ExecutorSites>();
        builder.Services.AddSingleton<IPostgresProvisionador, PostgresProvisionador>();
        builder.Services.AddHostedService<PublicacaoWorker>();
        builder.Services.AddHttpClient<IDeployer, DeployerHttp>(c => c.Timeout = TimeSpan.FromMinutes(6));
        builder.Services.AddHttpClient<Notas.Api.Services.Agente.IDeployerDoAgente, Notas.Api.Services.Agente.DeployerDoAgenteHttp>(
            c => c.Timeout = TimeSpan.FromSeconds(40));
        // Painel de plug-ins (spec 040): só leitura. Sem redirecionamento, o token não sai de api.github.com.
        builder.Services.Configure<Notas.Api.Endpoints.WhatsappOptions>(
            builder.Configuration.GetSection(Notas.Api.Endpoints.WhatsappOptions.SectionName));
        builder.Services.Configure<Notas.Api.Services.Painel.PainelOptions>(
            builder.Configuration.GetSection(Notas.Api.Services.Painel.PainelOptions.SectionName));
        builder.Services.AddHttpClient<Notas.Api.Services.Painel.IGithubDoPainel, Notas.Api.Services.Painel.GithubDoPainel>(
            c => c.Timeout = TimeSpan.FromSeconds(5)).ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler { AllowAutoRedirect = false });
        builder.Services.AddHttpClient<Notas.Api.Services.Painel.IDeployerDoPainel, Notas.Api.Services.Painel.DeployerDoPainelHttp>(
            c => c.Timeout = TimeSpan.FromSeconds(10));
        builder.Services.AddScoped<Notas.Api.Services.Painel.ListaDoPainel>();
        builder.Services.AddHttpClient<IVerificadorSaude, VerificadorSaudeHttp>(c => c.Timeout = TimeSpan.FromSeconds(5));

        builder.Services.AddSingleton<IProtetorDeSegredos, ProtetorDeSegredos>();
        builder.Services.AddScoped<ILlmExtractorFactory, LlmExtractorFactory>();

        // Token dos apps do Cérebro (arquivo do ops): o /api/core/revogados repassa o hash aos plug-ins. Os MCPs dos
        // apps são todos dos plug-ins desde a spec 035 (o Caddy manda /api/mcp/<app> para eles).
        builder.Services.AddSingleton<Notas.Api.Mcp.AppsMcpAuth>();
        builder.Services.AddHostedService<Notas.Api.Mcp.ArquivoDoOps>();

        builder.Services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(o => o.TokenValidationParameters = TokenService.ValidationParameters(jwtSecret, chaves, aceitarHs256Ate));
        builder.Services.AddAuthorization();

        builder.Services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = 429;
            o.AddPolicy("auth", ctx => RateLimitPartition.GetFixedWindowLimiter(
                ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 20,
                    Window = TimeSpan.FromMinutes(1),
                }));

            // "Testar" da IA (Configurações) faz uma chamada de verdade ao LLM com a chave do usuário: limite por usuário
            // autenticado, não por IP, para um token vazado não queimar a chave em laço.
            o.AddPolicy("ia-teste", ctx => RateLimitPartition.GetFixedWindowLimiter(
                ctx.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
                    ?? ctx.User.FindFirst("sub")?.Value
                    ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 30,
                    Window = TimeSpan.FromMinutes(1),
                }));

            // Páginas públicas sem login (link somente leitura de nota, spec 023): por IP, para
            // dificultar varrer tokens.
            o.AddPolicy("publico", ctx => RateLimitPartition.GetFixedWindowLimiter(
                ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 60,
                    Window = TimeSpan.FromMinutes(1),
                }));

        });

        options?.ConfigureServices?.Invoke(builder.Services);

        var app = builder.Build();

        // Todo tráfego chega via Caddy (e futuramente NPM) — confiar no X-Forwarded-For.
        app.UseForwardedHeaders(new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
            KnownNetworks = { },
            KnownProxies = { },
        });

        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            if (!postgres)
            {
                var dataSource = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(connectionString).DataSource;
                var dir = Path.GetDirectoryName(Path.GetFullPath(dataSource));
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            }
            Hub.Plugin.Esquema.Garantir(db);
            if (!postgres) db.Database.ExecuteSqlRaw("PRAGMA journal_mode=WAL; PRAGMA busy_timeout=5000;");
            Selo.SelarExistentes(db, chaves, pastaChaves);
        }

        // A autenticação vem antes do limitador porque a política "ia-teste" particiona por usuário.
        app.UseAuthentication();
        app.UseRateLimiter();
        app.UseAuthorization();

        // O health check toca o banco de propósito: um "ok" que não consulta nada passa
        // mesmo com o SQLite inacessível, e o deploy daria por bem-sucedido um servidor
        // que responde erro em toda tela.
        app.MapGet("/api/health", async (AppDbContext db, CancellationToken ct) =>
        {
            try
            {
                await db.Database.ExecuteSqlRawAsync("SELECT 1", ct);
                // "icu" diz se a imagem trouxe o banco de localização: sem ele o .NET
                // sobe em modo globalization-invariant, e foi assim que o dashboard de
                // finanças começou a responder 500 sem nenhum sinal externo.
                return Results.Ok(new
                {
                    status = "ok",
                    banco = "ok",
                    versao = Environment.GetEnvironmentVariable("App__Versao") ?? "desconhecida",
                    icu = Notas.Api.Services.CulturaBr.PtBrCompleto ? "ok" : "ausente",
                    exemploMes = Notas.Api.Services.CulturaBr.MesAbreviado(DateOnly.FromDateTime(DateTime.UtcNow)),
                });
            }
            catch (Exception ex)
            {
                return Results.Json(new { status = "degradado", banco = "falhou", erro = ex.Message },
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        });
        app.MapAuthEndpoints();
        app.MapAparelhosEndpoints();
        app.MapConfiguracaoIaEndpoints();
        app.MapSitesEndpoints();
        app.MapSistemaEndpoints();
        app.MapPluginsEndpoints();
        app.MapPainelPluginsEndpoints();
        app.MapOAuthNucleoEndpoints();
        app.MapAgenteNucleoEndpoints();
        app.MapWhatsappNucleoEndpoints();
        if (options?.Desktop == true || app.Configuration.GetValue<bool>("Desktop:Enabled")) app.MapDesktopAuthEndpoints();
        options?.MapExtra?.Invoke(app);

        // Versão desktop: o mesmo processo serve o Angular já compilado.
        if (!string.IsNullOrEmpty(options?.WebRoot))
        {
            app.UseDefaultFiles();
            app.UseStaticFiles();
            app.MapFallbackToFile("index.html");
        }

        return app;
    }
}
