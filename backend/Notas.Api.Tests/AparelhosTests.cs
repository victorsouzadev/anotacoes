using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Notas.Api.Data;
using Notas.Api.Services.Auth;
using Xunit;

namespace Notas.Api.Tests;

/// <summary>
/// Spec 043: o aparelho entra com senha uma vez e refaz a sessão sozinho até ser revogado. São três classes, cada uma
/// com a própria API, porque o login aceita 20 chamadas por minuto por IP.
/// </summary>
public abstract class AparelhosBase
{
    protected const string Senha = "Sup3rSecret!";
    protected const string ChromeAndroid = "Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Mobile Safari/537.36";
    protected readonly TasksApiFactory _factory;
    protected AparelhosBase(TasksApiFactory factory) => _factory = factory;

    protected static string NovoEmail() => $"apr_{Guid.NewGuid():N}@example.com";

    protected HttpClient Cliente(string? userAgent = null)
    {
        var c = _factory.CreateClient();
        if (userAgent is not null) c.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", userAgent);
        return c;
    }

    protected async Task<JsonElement> Registrar(HttpClient c, string email, object? aparelho = null)
    {
        var r = await c.PostAsJsonAsync("/api/auth/register", new { email, password = Senha, aparelho });
        r.EnsureSuccessStatusCode();
        return await r.Content.ReadFromJsonAsync<JsonElement>();
    }

    protected static async Task<JsonElement> Entrar(HttpClient c, string email, object? aparelho)
    {
        var r = await c.PostAsJsonAsync("/api/auth/login", new { email, password = Senha, aparelho });
        r.EnsureSuccessStatusCode();
        return await r.Content.ReadFromJsonAsync<JsonElement>();
    }

    protected static Task<HttpResponseMessage> Trocar(HttpClient c, string? credencial) =>
        c.PostAsJsonAsync("/api/auth/aparelho", new { deviceToken = credencial });

    protected static HttpRequestMessage Com(HttpMethod m, string url, string token, object? corpo = null)
    {
        var req = new HttpRequestMessage(m, url) { Content = corpo is null ? null : JsonContent.Create(corpo) };
        req.Headers.Authorization = new("Bearer", token);
        return req;
    }

    protected static async Task<List<JsonElement>> Listar(HttpClient c, string token)
    {
        var r = await c.SendAsync(Com(HttpMethod.Get, "/api/core/aparelhos", token));
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray().ToList();
    }

    protected static string S(JsonElement e, string campo) => e.GetProperty(campo).GetString()!;

    protected async Task NoBanco(Func<AppDbContext, Task> acao)
    {
        using var escopo = _factory.Services.CreateScope();
        await acao(escopo.ServiceProvider.GetRequiredService<AppDbContext>());
    }

}

public class AparelhosSessaoTests(TasksApiFactory factory) : AparelhosBase(factory), IClassFixture<TasksApiFactory>
{
    [Theory]
    [InlineData(ChromeAndroid, "navegador", "Chrome no Android")]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64; rv:132.0) Gecko/20100101 Firefox/132.0", "navegador", "Firefox no Windows")]
    [InlineData("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Safari/537.36 Edg/130.0.0.0", "navegador", "Edge no Windows")]
    [InlineData("Mozilla/5.0 (iPhone; CPU iPhone OS 18_0 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Mobile/15E148 Safari/604.1", "navegador", "Safari no iPhone")]
    [InlineData("Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.0 Safari/605.1.15", "navegador", "Safari no Mac")]
    [InlineData("okhttp/4.12.0", "app", "App")]
    [InlineData("Dalvik/2.1.0 (Linux; U; Android 14; Pixel 8 Build/AP2A)", "app", "App no Android")]
    [InlineData(null, "navegador", "Navegador")]
    public void Nome_inicial_vem_do_user_agent(string? ua, string tipo, string esperado) =>
        Assert.Equal(esperado, NomeDeAparelho.Deduzir(ua, tipo));

    [Fact]
    public void Nome_informado_e_limpo_e_cortado()
    {
        Assert.Null(NomeDeAparelho.Limpar("  \n "));
        Assert.Equal("Meu celular", NomeDeAparelho.Limpar("  Meu\u0007 celular "));
        Assert.Equal(NomeDeAparelho.Maximo, NomeDeAparelho.Limpar(new string('a', 200))!.Length);
    }

    [Fact]
    public async Task Login_sem_aparelho_responde_como_antes()
    {
        var c = Cliente();
        var corpo = await Registrar(c, NovoEmail());
        Assert.Equal(["accessToken", "refreshToken", "user"], corpo.EnumerateObject().Select(p => p.Name).Order());
        Assert.DoesNotContain(new JwtSecurityTokenHandler().ReadJwtToken(S(corpo, "accessToken")).Claims, x => x.Type == "apr");
        Assert.Empty(await Listar(c, S(corpo, "accessToken")));
    }

    [Fact]
    public async Task Aparelho_autorizado_refaz_a_sessao_sem_senha()
    {
        var c = Cliente(ChromeAndroid);
        var corpo = await Registrar(c, NovoEmail(), new { tipo = "navegador" });
        var credencial = S(corpo, "deviceToken");
        Assert.StartsWith("apr_", credencial);
        Assert.Equal("Chrome no Android", S(corpo.GetProperty("aparelho"), "nome"));

        // Só o hash fica no banco.
        await NoBanco(async db => Assert.False(await db.Aparelhos.AnyAsync(a => a.Hash == credencial)));

        for (var i = 0; i < 2; i++)
        {
            var r = await Trocar(c, credencial);
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            var nova = await r.Content.ReadFromJsonAsync<JsonElement>();
            Assert.False(nova.TryGetProperty("deviceToken", out _));
            var lista = await Listar(c, S(nova, "accessToken"));
            Assert.True(Assert.Single(lista).GetProperty("atual").GetBoolean());
        }
    }

    [Fact]
    public async Task Credencial_errada_ou_vazia_e_recusada()
    {
        var c = Cliente();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Trocar(c, "apr_naoexiste")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Trocar(c, null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Trocar(c, "")).StatusCode);
    }

    [Fact]
    public async Task Parado_60_dias_entra_e_parado_mais_de_um_ano_nao()
    {
        var c = Cliente();
        var corpo = await Registrar(c, NovoEmail(), new { });
        var id = S(corpo.GetProperty("aparelho"), "id");

        // 60 dias: a sessão de 30 dias já venceu, o aparelho não.
        await NoBanco(async db =>
        {
            await db.RefreshTokens.Where(t => t.AparelhoId == id).ExecuteDeleteAsync();
            await db.Aparelhos.Where(a => a.Id == id).ExecuteUpdateAsync(s => s.SetProperty(a => a.UltimoUso, DateTime.UtcNow.AddDays(-60)));
        });
        Assert.Equal(HttpStatusCode.OK, (await Trocar(c, S(corpo, "deviceToken"))).StatusCode);

        await NoBanco(db => db.Aparelhos.Where(a => a.Id == id).ExecuteUpdateAsync(s => s.SetProperty(a => a.UltimoUso, DateTime.UtcNow.AddDays(-366))));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Trocar(c, S(corpo, "deviceToken"))).StatusCode);
    }

    [Fact]
    public async Task Renovar_a_sessao_mantem_o_aparelho_e_marca_o_uso()
    {
        var c = Cliente();
        var corpo = await Registrar(c, NovoEmail(), new { });
        var id = S(corpo.GetProperty("aparelho"), "id");
        await NoBanco(db => db.Aparelhos.Where(a => a.Id == id).ExecuteUpdateAsync(s => s.SetProperty(a => a.UltimoUso, DateTime.UtcNow.AddDays(-10))));

        var r = await c.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = S(corpo, "refreshToken") });
        r.EnsureSuccessStatusCode();
        var nova = await r.Content.ReadFromJsonAsync<JsonElement>();
        var item = Assert.Single(await Listar(c, S(nova, "accessToken")));
        Assert.True(item.GetProperty("atual").GetBoolean());
        Assert.True(item.GetProperty("ultimoUso").GetDateTime() > DateTime.UtcNow.AddMinutes(-5));
    }

    [Fact]
    public async Task Reuso_derruba_as_sessoes_mas_o_aparelho_se_recupera()
    {
        var c = Cliente();
        var corpo = await Registrar(c, NovoEmail(), new { });
        var antigo = S(corpo, "refreshToken");
        var r1 = await c.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = antigo });
        r1.EnsureSuccessStatusCode();
        var novo = S(await r1.Content.ReadFromJsonAsync<JsonElement>(), "refreshToken");

        // Duas abas: a segunda usa o token já rotacionado, e a detecção de reuso derruba tudo.
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = antigo })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = novo })).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await Trocar(c, S(corpo, "deviceToken"))).StatusCode);
    }

}

public class AparelhosSaidaTests(TasksApiFactory factory) : AparelhosBase(factory), IClassFixture<TasksApiFactory>
{
    [Fact]
    public async Task Sair_revoga_o_aparelho()
    {
        var c = Cliente();
        var email = NovoEmail();
        var a = await Registrar(c, email, new { });
        var b = await Entrar(c, email, new { });

        // Pela credencial.
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsJsonAsync("/api/auth/logout", new { deviceToken = S(a, "deviceToken") })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Trocar(c, S(a, "deviceToken"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = S(a, "refreshToken") })).StatusCode);

        // Só pela sessão (cliente que não mandou a credencial).
        Assert.Equal(HttpStatusCode.OK, (await Trocar(c, S(b, "deviceToken"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await c.PostAsJsonAsync("/api/auth/logout", new { refreshToken = S(b, "refreshToken") })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Trocar(c, S(b, "deviceToken"))).StatusCode);
    }

    [Fact]
    public async Task Sessao_encerrada_por_saida_nao_derruba_as_outras()
    {
        var c = Cliente();
        var email = NovoEmail();
        var antigo = await Registrar(c, email); // app antigo, sem aparelho
        var b = await Entrar(c, email, new { });
        await c.PostAsJsonAsync("/api/auth/logout", new { refreshToken = S(b, "refreshToken") });

        // O token que saiu tenta renovar: recusa, e a sessão do app antigo continua.
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = S(b, "refreshToken") })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await c.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = S(antigo, "refreshToken") })).StatusCode);
    }

    [Fact]
    public async Task Linha_gravada_por_fora_nao_entra()
    {
        var c = Cliente();
        var corpo = await Registrar(c, NovoEmail(), new { });
        var usuario = S(corpo.GetProperty("user"), "id");
        const string forjada = "apr_forjada-por-um-plugin";
        var hash = Notas.Api.Auth.TokenService.HashToken(forjada);
        var id = Guid.NewGuid().ToString();
        // Insere sem passar pelo interceptor do selo, como faria um plug-in com acesso ao banco.
        await NoBanco(db => db.Database.ExecuteSqlAsync(
            $"INSERT INTO core_aparelhos (\"Id\", \"UsuarioId\", \"Nome\", \"Tipo\", \"Hash\", \"CriadoEm\") SELECT {id}, {usuario}, 'x', 'app', {hash}, \"CriadoEm\" FROM core_aparelhos LIMIT 1"));

        Assert.Equal(HttpStatusCode.Unauthorized, (await Trocar(c, forjada)).StatusCode);
        Assert.Single(await Listar(c, S(corpo, "accessToken")));

        // Trocar o hash de um aparelho de verdade também quebra o selo.
        var real = S(corpo.GetProperty("aparelho"), "id");
        await NoBanco(db => db.Aparelhos.Where(a => a.Id == real).ExecuteUpdateAsync(s => s.SetProperty(a => a.Hash, hash + "x")));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Trocar(c, S(corpo, "deviceToken"))).StatusCode);
    }


    [Fact]
    public async Task No_limite_sai_o_aparelho_ha_mais_tempo_sem_uso()
    {
        var corpo = await Registrar(Cliente(), NovoEmail(), new { nome = "o primeiro" });
        var usuario = S(corpo.GetProperty("user"), "id");
        var primeiro = S(corpo.GetProperty("aparelho"), "id");
        await NoBanco(db => db.Aparelhos.Where(a => a.Id == primeiro).ExecuteUpdateAsync(s => s.SetProperty(a => a.UltimoUso, DateTime.UtcNow.AddDays(-5))));

        // Direto no serviço: o login tem limite de tentativas por minuto.
        using var escopo = _factory.Services.CreateScope();
        var aparelhos = escopo.ServiceProvider.GetRequiredService<Aparelhos>();
        for (var i = 1; i < Aparelhos.MaximoPorConta; i++) await aparelhos.Criar(usuario, "app", $"n{i}", null);
        Assert.Equal(Aparelhos.MaximoPorConta, (await aparelhos.Ativos(usuario)).Count);

        await aparelhos.Criar(usuario, "app", "o novo", null);
        var ativos = await aparelhos.Ativos(usuario);
        Assert.Equal(Aparelhos.MaximoPorConta, ativos.Count);
        Assert.DoesNotContain(ativos, a => a.Id == primeiro);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Trocar(Cliente(), S(corpo, "deviceToken"))).StatusCode);
    }
}

public class AparelhosGestaoTests(TasksApiFactory factory) : AparelhosBase(factory), IClassFixture<TasksApiFactory>
{
    [Fact]
    public async Task Lista_renomeia_e_revoga()
    {
        var pc = Cliente("Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Safari/537.36");
        var cel = Cliente(ChromeAndroid);
        var email = NovoEmail();
        var a = await Registrar(pc, email, new { });
        var b = await Entrar(cel, email, new { tipo = "app", nome = "Tarefas no Pixel 8" });
        var tokenA = S(a, "accessToken");
        var idB = S(b.GetProperty("aparelho"), "id");

        var lista = await Listar(pc, tokenA);
        Assert.Equal(2, lista.Count);
        Assert.Equal("Chrome no Linux", S(lista[0], "nome")); // o atual vem primeiro
        Assert.True(lista[0].GetProperty("atual").GetBoolean());
        var outro = lista[1];
        Assert.Equal(("Tarefas no Pixel 8", "app", false), (S(outro, "nome"), S(outro, "tipo"), outro.GetProperty("atual").GetBoolean()));

        Assert.Equal(HttpStatusCode.NoContent, (await pc.SendAsync(Com(HttpMethod.Patch, $"/api/core/aparelhos/{idB}", tokenA, new { nome = " Celular novo " }))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await pc.SendAsync(Com(HttpMethod.Patch, $"/api/core/aparelhos/{idB}", tokenA, new { nome = "  " }))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await pc.SendAsync(Com(HttpMethod.Patch, $"/api/core/aparelhos/{idB}", tokenA, new { nome = new string('a', 61) }))).StatusCode);
        Assert.Equal("Celular novo", S((await Listar(cel, S(b, "accessToken"))).Single(x => S(x, "id") == idB), "nome"));
        // Renomear não invalida a credencial.
        Assert.Equal(HttpStatusCode.OK, (await Trocar(cel, S(b, "deviceToken"))).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await pc.SendAsync(Com(HttpMethod.Delete, $"/api/core/aparelhos/{idB}", tokenA))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await pc.SendAsync(Com(HttpMethod.Delete, $"/api/core/aparelhos/{idB}", tokenA))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Trocar(cel, S(b, "deviceToken"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await cel.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = S(b, "refreshToken") })).StatusCode);
        Assert.Single(await Listar(pc, tokenA));
        // Quem revogou continua dentro.
        Assert.Equal(HttpStatusCode.OK, (await pc.PostAsJsonAsync("/api/auth/refresh", new { refreshToken = S(a, "refreshToken") })).StatusCode);

        // Desfazer a revogação direto no banco não devolve o acesso.
        await NoBanco(db => db.Aparelhos.Where(x => x.Id == idB).ExecuteUpdateAsync(s => s.SetProperty(x => x.RevogadoEm, (DateTime?)null)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await Trocar(cel, S(b, "deviceToken"))).StatusCode);
    }

    [Fact]
    public async Task Revogar_os_outros_poupa_o_atual()
    {
        var c = Cliente();
        var email = NovoEmail();
        var a = await Registrar(c, email, new { });
        var b = await Entrar(c, email, new { });
        var d = await Entrar(c, email, new { });

        var r = await c.SendAsync(Com(HttpMethod.Post, "/api/core/aparelhos/revogar-outros", S(a, "accessToken")));
        Assert.Equal(2, (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("revogados").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await Trocar(c, S(a, "deviceToken"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Trocar(c, S(b, "deviceToken"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Trocar(c, S(d, "deviceToken"))).StatusCode);
    }

    [Fact]
    public async Task Uma_conta_nao_ve_nem_mexe_no_aparelho_de_outra()
    {
        var c = Cliente();
        var a = await Registrar(c, NovoEmail(), new { });
        var b = await Registrar(c, NovoEmail(), new { });
        var idA = S(a.GetProperty("aparelho"), "id");
        var tokenB = S(b, "accessToken");

        Assert.DoesNotContain(await Listar(c, tokenB), x => S(x, "id") == idA);
        Assert.Equal(HttpStatusCode.NotFound, (await c.SendAsync(Com(HttpMethod.Delete, $"/api/core/aparelhos/{idA}", tokenB))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await c.SendAsync(Com(HttpMethod.Patch, $"/api/core/aparelhos/{idA}", tokenB, new { nome = "meu" }))).StatusCode);
        await c.SendAsync(Com(HttpMethod.Post, "/api/core/aparelhos/revogar-outros", tokenB));
        Assert.Equal(HttpStatusCode.OK, (await Trocar(c, S(a, "deviceToken"))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await c.GetAsync("/api/core/aparelhos")).StatusCode);
    }
}
