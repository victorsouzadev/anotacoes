using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Notas.Api.Data;
using Notas.Api.Services.Plugins;
using Xunit;

namespace Notas.Api.Tests;

/// <summary>Spec 041 (T009/T010): sessão do plug-in whatsapp em nome do dono (contracts/nucleo-whatsapp.md).</summary>
public class WhatsappNucleoTests : IClassFixture<WhatsappNucleoTests.Fabrica>
{
    private const string SegredoWhatsapp = "segredo-de-servico-do-plugin-whatsapp-0123456789";
    private const string SegredoOutro = "segredo-de-servico-de-outro-plugin-whats-0123456789";
    private const string Dono = "dono-whatsapp@teste.com";

    public class Fabrica : TasksApiFactory, IAsyncLifetime
    {
        public readonly string Lock = Path.Combine(Path.GetTempPath(), $"plugins-{Guid.NewGuid():N}.lock");

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            // tarefas comentada = desligada; anotacao ligada, mas fora da lista fechada.
            File.WriteAllText(Lock, string.Join('\n',
                "whatsapp: ghcr.io/victorsouzadev/hub-whatsapp@v1",
                "financas: ghcr.io/victorsouzadev/hub-financas@v1",
                "# tarefas: ghcr.io/victorsouzadev/hub-tarefas@v1",
                "cerebro: ghcr.io/victorsouzadev/hub-cerebro@v1",
                "anotacao: ghcr.io/victorsouzadev/hub-anotacao@v1", ""));
            builder.UseSetting("Plugins:Lock", Lock);
            builder.UseSetting("Whatsapp:Dono", Dono.ToUpperInvariant());
            // Sem o arquivo do deployer, a primeira rodada do health apaga o estado semeado; num host novo do
            // WithWebHostBuilder ela pode cair depois do Semear e o segredo vira 401.
            builder.ConfigureTestServices(s => s.Remove(s.Single(d => d.ImplementationType == typeof(CacheDeHealth))));
        }

        Task IAsyncLifetime.DisposeAsync()
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            File.Delete(Lock);
            return base.DisposeAsync();
        }
    }

    private readonly Fabrica _f;

    public WhatsappNucleoTests(Fabrica f)
    {
        _f = f;
        Semear(f.Services);
    }

    /// <summary>Estado dos plug-ins com o hash dos segredos, semeado de novo em cada host do WithWebHostBuilder.</summary>
    private static void Semear(IServiceProvider sp)
    {
        using var s = sp.CreateScope();
        var db = s.ServiceProvider.GetRequiredService<AppDbContext>();
        foreach (var (id, segredo) in new[] { ("whatsapp", SegredoWhatsapp), ("exemplo", SegredoOutro) })
            if (!db.PluginsEstado.Any(p => p.Id == id))
                db.PluginsEstado.Add(new PluginEstado
                {
                    Id = id, Versao = "v1", NoAr = true,
                    Manifesto = $$"""{"id":"{{id}}","nome":"{{id}}","icone":"grid","rota":"/{{id}}","porta":8080,"health":"/{{id}}/api/health","usaIa":true}""",
                    SegredoServicoHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(segredo))).ToLowerInvariant(),
                });
        db.SaveChanges();
    }

    private static HttpClient Cliente(WebApplicationFactory<Program> f, string? segredo)
    {
        var c = f.CreateClient();
        if (segredo is not null) c.DefaultRequestHeaders.Authorization = new("Bearer", segredo);
        return c;
    }

    private async Task GarantirDono()
    {
        var r = await _f.CreateClient().PostAsJsonAsync("/api/auth/register", new { email = Dono, password = "Sup3rSecret!" });
        Assert.True(r.IsSuccessStatusCode || r.StatusCode == HttpStatusCode.Conflict, $"registro: {r.StatusCode}");
    }

    [Fact]
    public async Task Com_o_segredo_do_whatsapp_recebe_tokens_curtos_do_dono()
    {
        await GarantirDono();
        var r = await Cliente(_f, SegredoWhatsapp).PostAsync("/api/core/whatsapp/sessao", null);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var corpo = await r.Content.ReadFromJsonAsync<JsonElement>();
        var usuario = corpo.GetProperty("usuario").GetString();
        var tokens = corpo.GetProperty("tokens").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!);

        // Só as audiências ligadas da lista fechada: tarefas está comentada e a anotação nunca entra.
        Assert.Equal(["cerebro", "financas", "whatsapp"], tokens.Keys.Order());
        foreach (var (aud, token) in tokens)
        {
            var jwt = new JwtSecurityTokenHandler().ReadJwtToken(token);
            Assert.Equal([aud], jwt.Audiences);
            Assert.Equal(usuario, jwt.Subject);
            Assert.Equal("ES256", jwt.Header.Alg);
            Assert.InRange(jwt.ValidTo - DateTime.UtcNow, TimeSpan.FromMinutes(4), TimeSpan.FromMinutes(5.1));
            Assert.False(string.IsNullOrEmpty(jwt.Id));
        }
    }

    [Fact]
    public async Task Outro_plugin_ou_sem_segredo_recebe_401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Cliente(_f, SegredoOutro).PostAsync("/api/core/whatsapp/sessao", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Cliente(_f, null).PostAsync("/api/core/whatsapp/sessao", null)).StatusCode);
    }

    [Fact]
    public async Task Sem_dono_configurado_recebe_404()
    {
        using var semDono = _f.WithWebHostBuilder(b => b.UseSetting("Whatsapp:Dono", ""));
        Semear(semDono.Services);
        Assert.Equal(HttpStatusCode.NotFound, (await Cliente(semDono, SegredoWhatsapp).PostAsync("/api/core/whatsapp/sessao", null)).StatusCode);
    }

    [Fact]
    public async Task Dono_sem_conta_recebe_404()
    {
        using var outro = _f.WithWebHostBuilder(b => b.UseSetting("Whatsapp:Dono", "ninguem@teste.com"));
        Semear(outro.Services);
        Assert.Equal(HttpStatusCode.NotFound, (await Cliente(outro, SegredoWhatsapp).PostAsync("/api/core/whatsapp/sessao", null)).StatusCode);
    }

    [Fact]
    public void Lista_fechada_nunca_tem_a_anotacao()
    {
        Assert.DoesNotContain("anotacao", Notas.Api.Endpoints.WhatsappNucleoEndpoints.AudienciasDoWhatsapp);
        Assert.Equal(["cerebro", "financas", "whatsapp"],
            Notas.Api.Endpoints.AgenteNucleoEndpoints.IdsLigados("cerebro: a/b@1\n# tarefas: a/c@1\nfinancas: a/d@2 # nota\nwhatsapp: a/e@3\n").Order());
    }
}
