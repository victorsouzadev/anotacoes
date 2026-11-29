using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Hub.Plugin;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Notas.Api.Data;
using Notas.Api.Services.Painel;
using Xunit;

namespace Notas.Api.Tests;

/// <summary>
/// Spec 040, T024 e T028: revisar, executar e acompanhar as operações do painel, do preparo ao deploy. Cada teste usa um
/// plug-in próprio do registro da fábrica, para não depender da ordem.
/// </summary>
public class PainelOperacoesTests(FabricaDoPainel f) : IClassFixture<FabricaDoPainel>
{
    private static async Task<JsonElement> Json(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    private async Task<(HttpClient C, JsonElement Revisao)> Revisar(string id, string acao, string? versao, HttpStatusCode esperado = HttpStatusCode.OK)
    {
        var c = await f.Entrar(FabricaDoPainel.Admin);
        var r = await c.PostAsJsonAsync($"/api/painel/plugins/{id}/revisar", new { acao, versao });
        Assert.Equal(esperado, r.StatusCode);
        return (c, await Json(r));
    }

    private static async Task<HttpResponseMessage> Executar(HttpClient c, string id, string? confirmacao, bool? congelado = null) =>
        await c.PostAsJsonAsync($"/api/painel/plugins/{id}/executar", new { confirmacao, confirmaCongelado = congelado });

    /// <summary>O host regrava o plugins.lock e o estado.json quando sobe: sobe antes de mexer neles.</summary>
    private void Subir() => _ = f.Services;

    private void AcrescentarAoLock(string linha)
    {
        Subir();
        File.AppendAllText(Path.Combine(f.Pasta, "plugins.lock"), linha + "\n");
    }

    private void TrocarNoLock(string de, string para)
    {
        Subir();
        var arq = Path.Combine(f.Pasta, "plugins.lock");
        File.WriteAllText(arq, File.ReadAllText(arq).Replace(de, para));
    }

    private void GravarNoEstado(string id, string versao, bool ativo, bool noAr, string? falha = null)
    {
        Subir();
        var arq = Path.Combine(f.Pasta, "estado.json");
        var e = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(File.ReadAllText(arq))!;
        e[id] = JsonSerializer.SerializeToElement(new
        {
            id, imagem = "x", versao, noAr, ativo, ultimaFalha = falha, atualizadoEm = DateTime.UtcNow.AddMinutes(1),
            manifesto = new { id, nome = id, icone = "grid", contrato = 1, rota = "/" + id, porta = 8080, health = $"/{id}/h", tabelas = new { prefixo = id + "_" } },
        });
        File.WriteAllText(arq, JsonSerializer.Serialize(e));
    }

    private int OperacoesDe(string id)
    {
        using var s = f.Services.CreateScope();
        return s.ServiceProvider.GetRequiredService<AppDbContext>().OperacoesDoPainel.Count(o => o.PluginId == id);
    }

    [Fact]
    public async Task Por_no_ar_prepara_abre_o_pr_e_acompanha_ate_o_deploy()
    {
        var (c, rev) = await Revisar("pnovo", Acoes.PorNoAr, "abc1234");
        Assert.Equal(JsonValueKind.Null, rev.GetProperty("linhaAntes").ValueKind);
        Assert.Equal("pnovo: ghcr.io/victorsouzadev/hub-pnovo@abc1234", rev.GetProperty("linhaDepois").GetString());
        Assert.Equal(4, rev.GetProperty("passos").GetArrayLength());
        Assert.Contains(rev.GetProperty("avisos").EnumerateArray(), a => a.GetString()!.Contains("data/plugins/env/pnovo.env"));
        Assert.Equal(0, OperacoesDe("pnovo")); // revisar não grava

        var ex = await Executar(c, "pnovo", rev.GetProperty("confirmacao").GetString());
        Assert.Equal(HttpStatusCode.Accepted, ex.StatusCode);
        var op = await Json(ex);
        var opId = op.GetProperty("id").GetString()!;
        Assert.Equal(EstadosDaOperacao.PedindoPr, op.GetProperty("estado").GetString());
        Assert.Contains("pnovo", f.Deployer.Preparos);
        Assert.Contains(f.Github.Disparos, d => d == (opId, "pnovo", "ligar", "abc1234", null));

        async Task<string> Estado() => (await c.GetFromJsonAsync<JsonElement>($"/api/painel/plugins/operacoes/{opId}")).GetProperty("estado").GetString()!;
        f.Github.Prs[opId] = new PrDoPainel(77, true, false);
        Assert.Equal(EstadosDaOperacao.PrAberto, await Estado());
        var aberta = await c.GetFromJsonAsync<JsonElement>($"/api/painel/plugins/operacoes/{opId}");
        Assert.EndsWith("/pull/77", aberta.GetProperty("prUrl").GetString());
        f.Github.Prs[opId] = new PrDoPainel(77, false, true);
        Assert.Equal(EstadosDaOperacao.AguardandoDeploy, await Estado());
        GravarNoEstado("pnovo", "abc1234", ativo: true, noAr: true);
        Assert.Equal(EstadosDaOperacao.Concluida, await Estado());

        var hist = await c.GetFromJsonAsync<JsonElement>("/api/painel/plugins/operacoes?id=pnovo");
        Assert.Equal(opId, hist[0].GetProperty("id").GetString());
    }

    [Fact]
    public async Task Confirmacao_e_de_uso_unico_e_do_plugin_revisado()
    {
        AcrescentarAoLock("pusounico: ghcr.io/victorsouzadev/hub-pusounico@1111111");
        var (c, rev) = await Revisar("pusounico", Acoes.Desligar, null);
        var codigo = rev.GetProperty("confirmacao").GetString();
        Assert.Equal(HttpStatusCode.Gone, (await Executar(c, "notas", codigo)).StatusCode);       // de outro plug-in
        Assert.Equal(HttpStatusCode.Accepted, (await Executar(c, "pusounico", codigo)).StatusCode);
        Assert.Equal(HttpStatusCode.Gone, (await Executar(c, "pusounico", codigo)).StatusCode);   // já usada
        Assert.Equal(HttpStatusCode.Gone, (await Executar(c, "pusounico", "inventada")).StatusCode);
        Assert.Single(f.Github.Disparos, d => d.Id == "pusounico");
    }

    [Fact]
    public async Task Registro_que_mudou_depois_da_revisao_e_recusado_sem_gravar()
    {
        AcrescentarAoLock("pmudou: ghcr.io/victorsouzadev/hub-pmudou@1111111");
        var (c, rev) = await Revisar("pmudou", Acoes.Atualizar, "abc1234");
        Assert.Equal("pmudou: ghcr.io/victorsouzadev/hub-pmudou@1111111", rev.GetProperty("linhaAntes").GetString());
        TrocarNoLock("hub-pmudou@1111111", "hub-pmudou@2222222");
        Assert.Equal(HttpStatusCode.Conflict, (await Executar(c, "pmudou", rev.GetProperty("confirmacao").GetString())).StatusCode);
        Assert.Equal(0, OperacoesDe("pmudou"));
        Assert.DoesNotContain(f.Github.Disparos, d => d.Id == "pmudou");
    }

    [Fact]
    public async Task Duas_abas_juntas_abrem_uma_operacao_so()
    {
        AcrescentarAoLock("pabas: ghcr.io/victorsouzadev/hub-pabas@1111111");
        var (c, a) = await Revisar("pabas", Acoes.Atualizar, "abc1234");
        var (_, b) = await Revisar("pabas", Acoes.Atualizar, "abc1234");
        var rs = await Task.WhenAll(Executar(c, "pabas", a.GetProperty("confirmacao").GetString()),
            Executar(c, "pabas", b.GetProperty("confirmacao").GetString()));
        Assert.Equal([HttpStatusCode.Accepted, HttpStatusCode.Conflict], rs.Select(r => r.StatusCode).Order());
        Assert.Equal(1, OperacoesDe("pabas"));
        Assert.Single(f.Github.Disparos, d => d.Id == "pabas");
        // Com uma operação aberta, a revisão também recusa.
        await Revisar("pabas", Acoes.Desligar, null, HttpStatusCode.Conflict);
    }

    [Theory]
    [InlineData("pregra", "apagar", "abc1234")]       // ação desconhecida
    [InlineData("pregra", Acoes.PorNoAr, "xyz")]      // versão fora do padrão
    [InlineData("notas", Acoes.PorNoAr, "abc1234")]   // já está no registro
    [InlineData("pregra", Acoes.PorNoAr, "bbbbbbb")]  // imagem não publicada
    [InlineData("pregra", Acoes.Atualizar, "abc1234")] // não está no registro
    [InlineData("postgres", Acoes.PorNoAr, "abc1234")] // id reservado
    public async Task Regra_que_falha_nao_grava_nem_dispara(string id, string acao, string versao)
    {
        var (_, rev) = await Revisar(id, acao, versao, HttpStatusCode.UnprocessableEntity);
        Assert.True(rev.GetProperty("regras").GetArrayLength() > 0);
        Assert.Equal(0, OperacoesDe(id));
        Assert.DoesNotContain(f.Github.Disparos, d => d.Id == id);
    }

    [Fact]
    public async Task Preparo_que_falha_encerra_a_operacao_e_deixa_pedir_de_novo()
    {
        f.Deployer.Preparo = new([new("papel", Etapas.Feita), new("schema", Etapas.Falhou, "o schema existe com outro dono")], null);
        try
        {
            var (c, rev) = await Revisar("pfalha", Acoes.PorNoAr, "abc1234");
            var op = await Json(await Executar(c, "pfalha", rev.GetProperty("confirmacao").GetString()));
            Assert.Equal(EstadosDaOperacao.Falhou, op.GetProperty("estado").GetString());
            Assert.Contains(op.GetProperty("etapas").EnumerateArray(), e => (e.GetProperty("motivo").GetString() ?? "").Contains("schema"));
            Assert.DoesNotContain(f.Github.Disparos, d => d.Id == "pfalha");
        }
        finally { f.Deployer.Preparo = new DeployerDoPainelFalso().Preparo; }
        // Sem operação aberta, uma nova revisão passa e o pedido refaz só o que falta.
        var (c2, rev2) = await Revisar("pfalha", Acoes.PorNoAr, "abc1234");
        Assert.Equal(HttpStatusCode.Accepted, (await Executar(c2, "pfalha", rev2.GetProperty("confirmacao").GetString())).StatusCode);
    }

    [Fact]
    public async Task Pr_fechado_sem_merge_cancela()
    {
        AcrescentarAoLock("pfechado: ghcr.io/victorsouzadev/hub-pfechado@1111111");
        var (c, rev) = await Revisar("pfechado", Acoes.Desligar, null);
        var opId = (await Json(await Executar(c, "pfechado", rev.GetProperty("confirmacao").GetString()))).GetProperty("id").GetString()!;
        f.Github.Prs[opId] = new PrDoPainel(88, false, false);
        var op = await c.GetFromJsonAsync<JsonElement>($"/api/painel/plugins/operacoes/{opId}");
        Assert.Equal(EstadosDaOperacao.Cancelada, op.GetProperty("estado").GetString());
        Assert.NotEqual(JsonValueKind.Null, op.GetProperty("concluidaEm").ValueKind);
    }

    // T028 (US3): atualizar, voltar, desligar e religar mandam a ação certa ao workflow, e o congelado pede de novo.
    [Fact]
    public async Task Atualizar_voltar_desligar_e_religar_viram_a_acao_do_workflow()
    {
        AcrescentarAoLock("pacoes: ghcr.io/victorsouzadev/hub-pacoes@1111111");
        AcrescentarAoLock("# pvelho: ghcr.io/victorsouzadev/hub-pvelho@abc1234");
        f.Deployer.Publicadas.Add("0000000");

        async Task<string> Fazer(string id, string acao, string? versao)
        {
            var (c, rev) = await Revisar(id, acao, versao);
            var op = await Json(await Executar(c, id, rev.GetProperty("confirmacao").GetString()));
            var opId = op.GetProperty("id").GetString()!;
            // Encerra para a próxima ação do mesmo plug-in: PR fechado sem merge.
            f.Github.Prs[opId] = new PrDoPainel(1, false, false);
            await c.GetAsync($"/api/painel/plugins/operacoes/{opId}");
            return opId;
        }

        var a = await Fazer("pacoes", Acoes.Atualizar, "abc1234");
        Assert.Contains(f.Github.Disparos, d => d == (a, "pacoes", "versao", "abc1234", "1111111"));
        var v = await Fazer("pacoes", Acoes.Voltar, "0000000");
        Assert.Contains(f.Github.Disparos, d => d == (v, "pacoes", "versao", "0000000", "1111111"));
        var d = await Fazer("pacoes", Acoes.Desligar, null);
        Assert.Contains(f.Github.Disparos, x => x == (d, "pacoes", "desligar", null, "1111111"));
        var (_, desligarRev) = await Revisar("pvelho", Acoes.Desligar, null, HttpStatusCode.UnprocessableEntity);
        Assert.True(desligarRev.GetProperty("regras").GetArrayLength() > 0);

        var r = await Fazer("pvelho", Acoes.Religar, "abc1234");
        Assert.Contains(f.Github.Disparos, x => x == (r, "pvelho", "ligar", "abc1234", "abc1234"));
        Assert.Contains("pvelho", f.Deployer.Preparos);
        Assert.DoesNotContain("pacoes", f.Deployer.Preparos); // só pôr no ar e religar preparam o banco
    }

    [Fact]
    public async Task Congelado_pede_a_segunda_confirmacao_sem_gastar_o_codigo()
    {
        AcrescentarAoLock("pcongelado: ghcr.io/victorsouzadev/hub-pcongelado@1111111");
        f.Github.Congelado = true;
        try
        {
            var (c, rev) = await Revisar("pcongelado", Acoes.Atualizar, "abc1234");
            Assert.True(rev.GetProperty("exigeSegundaConfirmacao").GetBoolean());
            var codigo = rev.GetProperty("confirmacao").GetString();
            Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Executar(c, "pcongelado", codigo)).StatusCode);
            Assert.Equal(HttpStatusCode.Accepted, (await Executar(c, "pcongelado", codigo, congelado: true)).StatusCode);
        }
        finally { f.Github.Congelado = false; }
    }

    [Fact]
    public async Task Sem_token_de_disparo_a_revisao_explica_o_que_falta()
    {
        f.Github.PodeDisparar = false;
        try
        {
            var (_, rev) = await Revisar("ptoken", Acoes.PorNoAr, "abc1234", HttpStatusCode.ServiceUnavailable);
            Assert.Contains("PAINEL_GITHUB_DISPARO", rev.GetProperty("falta").GetString());
        }
        finally { f.Github.PodeDisparar = true; }
    }

    [Fact]
    public async Task Tabela_volta_num_banco_que_ja_existe_e_o_indice_aceita_uma_aberta_por_plugin()
    {
        await f.Entrar(FabricaDoPainel.Admin);
        using var s = f.Services.CreateScope();
        var db = s.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Database.ExecuteSqlRaw("DROP TABLE core_plugins_operacoes");
        Esquema.Garantir(db);
        var autor = db.Users.Single(u => u.Email == FabricaDoPainel.Admin).Id;
        OperacaoDoPainel Nova(DateTime? concluida) => new()
        {
            PluginId = "pindice", Acao = Acoes.Desligar, Imagem = "x", AutorId = autor, Estado = "x",
            CriadaEm = DateTime.UtcNow, AtualizadaEm = DateTime.UtcNow, ConcluidaEm = concluida,
        };
        db.OperacoesDoPainel.AddRange(Nova(DateTime.UtcNow), Nova(DateTime.UtcNow), Nova(null));
        await db.SaveChangesAsync();
        db.OperacoesDoPainel.Add(Nova(null));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }
}
