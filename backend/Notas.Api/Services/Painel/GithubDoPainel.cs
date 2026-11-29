using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using Hub.Plugin;
using Microsoft.Extensions.Options;

namespace Notas.Api.Services.Painel;

/// <summary>O GitHub não respondeu como esperado. A mensagem nunca leva o token nem a resposta.</summary>
public class GithubException(string mensagem) : Exception(mensagem);

public record CommitDoPlugin(string Versao, string Mensagem, DateTime? Data);

/// <param name="Estado"><c>feita</c>, <c>pendente</c> ou <c>falhou</c>.</param>
public record CiDoCommit(string Estado);

/// <summary>PR do núcleo aberto pelo <c>plugins-lock.yml</c> para uma operação do painel.</summary>
public record PrDoPainel(int Numero, bool Aberto, bool Mesclado);

/// <summary>Leituras do GitHub para o painel (spec 040, contracts/workflow.md).</summary>
public interface IGithubDoPainel
{
    bool Ligado { get; }
    /// <summary>Ids dos repositórios <c>hub-&lt;id&gt;</c> do dono, fora o modelo e o exemplo.</summary>
    Task<List<string>> IdsAsync(CancellationToken ct);
    Task<List<CommitDoPlugin>> CommitsAsync(string id, CancellationToken ct);
    /// <summary>CI por commit curto. Commit sem execução não aparece.</summary>
    Task<Dictionary<string, CiDoCommit>> CiAsync(string id, CancellationToken ct);
    /// <summary><c>plugin.json</c> do commit; nulo quando não existe.</summary>
    Task<string?> ManifestoAsync(string id, string versao, CancellationToken ct);

    /// <summary>Há token de disparo (o único que chama o <c>plugins-lock.yml</c>).</summary>
    bool PodeDisparar { get; }
    /// <summary>Um <c>dispatches</c> do <c>plugins-lock.yml</c> na <c>main</c> do núcleo (contracts/workflow.md).</summary>
    Task DispararAsync(string operacao, string id, string acao, string? versao, string? versaoAntes, CancellationToken ct);
    /// <summary>O PR da branch <c>painel/&lt;operacao&gt;</c>; nulo enquanto não existe.</summary>
    Task<PrDoPainel?> PrDaOperacaoAsync(string operacao, CancellationToken ct);
    /// <summary>Número de um PR aberto do plug-in (linha <c>plugin: &lt;id&gt;</c> no corpo); nulo se não há.</summary>
    Task<int?> PrAbertoDoPluginAsync(string id, CancellationToken ct);
}

public partial class GithubDoPainel(HttpClient http, IOptions<PainelOptions> opcoes) : IGithubDoPainel
{
    public static readonly string[] ForaDaLista = ["modelo", "exemplo"];
    private const string Base = "https://api.github.com";
    private readonly PainelOptions _o = opcoes.Value;

    [GeneratedRegex(@"\A[0-9a-f]{7,40}\z")] private static partial Regex Commit();
    [GeneratedRegex(@"\A[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\z")] private static partial Regex Uuid();

    public bool Ligado => !string.IsNullOrWhiteSpace(_o.GithubLeitura);
    public bool PodeDisparar => !string.IsNullOrWhiteSpace(_o.GithubDisparo);

    /// <summary>
    /// As únicas chamadas ao repositório do núcleo: ler os PRs (repositório público, com o token de leitura) e um POST,
    /// o <c>dispatches</c> do <c>plugins-lock.yml</c>. Qualquer outra é recusada antes de sair da VPS.
    /// </summary>
    public static bool UrlDoNucleoPermitida(HttpMethod metodo, Uri u, string dono, string repositorio)
    {
        if (u.Scheme != "https" || u.Host != "api.github.com" || !u.IsDefaultPort || u.UserInfo.Length > 0) return false;
        var raiz = $"/repos/{dono}/{repositorio}/";
        if (!u.AbsolutePath.StartsWith(raiz, StringComparison.Ordinal)) return false;
        var resto = u.PathAndQuery[raiz.Length..];
        if (metodo == HttpMethod.Post) return resto == "actions/workflows/plugins-lock.yml/dispatches";
        if (metodo != HttpMethod.Get) return false;
        if (resto == "pulls?state=open&per_page=100") return true;
        var m = Regex.Match(resto, @"\Apulls\?state=all&head=(?<d>[^:&]+):painel/(?<op>[0-9a-f-]{36})&per_page=5\z");
        return m.Success && m.Groups["d"].Value == dono && Uuid().IsMatch(m.Groups["op"].Value);
    }

    /// <summary>As únicas leituras permitidas. Qualquer outra URL é recusada antes de sair da VPS.</summary>
    public static bool UrlPermitida(Uri u, string dono)
    {
        if (u.Scheme != "https" || u.Host != "api.github.com" || !u.IsDefaultPort || u.UserInfo.Length > 0) return false;
        if (Regex.IsMatch(u.PathAndQuery, @"\A/user/repos\?affiliation=owner&per_page=100&page=[1-5]\z")) return true;
        var m = Regex.Match(u.PathAndQuery,
            @"\A/repos/(?<d>[^/]+)/hub-(?<id>[a-z0-9-]+)/(?:commits\?sha=main&per_page=10|actions/runs\?branch=main&per_page=50|contents/plugin\.json\?ref=[0-9a-f]{7,40})\z");
        return m.Success && m.Groups["d"].Value == dono && RegrasDoManifesto.IdPermitido(m.Groups["id"].Value);
    }

    public async Task<List<string>> IdsAsync(CancellationToken ct)
    {
        var ids = new List<string>();
        for (var pagina = 1; pagina <= 5; pagina++)
        {
            var j = await Json($"/user/repos?affiliation=owner&per_page=100&page={pagina}", ct);
            foreach (var r in j.EnumerateArray())
            {
                var nome = r.GetProperty("name").GetString() ?? "";
                var dono = r.GetProperty("owner").GetProperty("login").GetString();
                if (dono != _o.Dono || !nome.StartsWith("hub-", StringComparison.Ordinal)) continue;
                if (r.TryGetProperty("archived", out var a) && a.ValueKind == JsonValueKind.True) continue;
                var id = nome["hub-".Length..];
                if (RegrasDoManifesto.IdPermitido(id) && !ForaDaLista.Contains(id)) ids.Add(id);
            }
            if (j.GetArrayLength() < 100) break;
        }
        return ids.Distinct().Order(StringComparer.Ordinal).ToList();
    }

    public async Task<List<CommitDoPlugin>> CommitsAsync(string id, CancellationToken ct)
    {
        var j = await Json($"/repos/{_o.Dono}/hub-{id}/commits?sha=main&per_page=10", ct);
        return j.EnumerateArray().Select(c =>
        {
            var commit = c.GetProperty("commit");
            var mensagem = (commit.GetProperty("message").GetString() ?? "").Split('\n', 2)[0].Trim();
            DateTime? data = commit.TryGetProperty("committer", out var k) && k.TryGetProperty("date", out var d) && d.TryGetDateTime(out var v) ? v : null;
            return new CommitDoPlugin(c.GetProperty("sha").GetString()![..7], mensagem.Length > 120 ? mensagem[..120] : mensagem, data);
        }).ToList();
    }

    public async Task<Dictionary<string, CiDoCommit>> CiAsync(string id, CancellationToken ct)
    {
        var j = await Json($"/repos/{_o.Dono}/hub-{id}/actions/runs?branch=main&per_page=50", ct);
        return j.GetProperty("workflow_runs").EnumerateArray()
            .Where(r => Texto(r, "head_sha").Length >= 7 && Texto(r, "event") == "push")
            .GroupBy(r => Texto(r, "head_sha")[..7])
            .ToDictionary(g => g.Key, g => new CiDoCommit(EstadoDaCi(g.Select(r => (Texto(r, "status"), Texto(r, "conclusion"))))));
    }

    /// <summary>Uma falha basta; sem falha, uma execução aberta deixa pendente; só com sucesso fica feita.</summary>
    public static string EstadoDaCi(IEnumerable<(string Status, string Conclusao)> execucoes)
    {
        var l = execucoes.ToList();
        if (l.Any(x => x.Status == "completed" && x.Conclusao is not ("success" or "skipped" or "neutral"))) return Etapas.Falhou;
        if (l.Any(x => x.Status != "completed")) return Etapas.Pendente;
        return l.Any(x => x.Conclusao == "success") ? Etapas.Feita : Etapas.Pendente;
    }

    public async Task<string?> ManifestoAsync(string id, string versao, CancellationToken ct)
    {
        if (!Commit().IsMatch(versao)) throw new GithubException("versão inválida");
        using var r = await Pedir($"/repos/{_o.Dono}/hub-{id}/contents/plugin.json?ref={versao}", "application/vnd.github.raw+json", ct);
        if (r.StatusCode == HttpStatusCode.NotFound) return null;
        Conferir(r);
        return await Corpo(r, ct);
    }

    public async Task DispararAsync(string operacao, string id, string acao, string? versao, string? versaoAntes, CancellationToken ct)
    {
        if (!PodeDisparar) throw new GithubException("Falta o token de disparo.");
        if (!Uuid().IsMatch(operacao) || !RegrasDoManifesto.IdPermitido(id) || acao is not ("ligar" or "versao" or "desligar")
            || versao is not null && !Regex.IsMatch(versao, @"\A[0-9a-f]{7}\z") || versaoAntes is not null && !Regex.IsMatch(versaoAntes, @"\A[0-9a-f]{7}\z"))
            throw new GithubException("Pedido recusado.");
        var corpo = JsonSerializer.Serialize(new
        {
            @ref = "main",
            inputs = new Dictionary<string, string>
            {
                ["operacao"] = operacao, ["id"] = id, ["acao"] = acao, ["versao"] = versao ?? "", ["versao_antes"] = versaoAntes ?? "",
            },
        });
        using var r = await Enviar(HttpMethod.Post, $"/repos/{_o.Dono}/{_o.RepositorioNucleo}/actions/workflows/plugins-lock.yml/dispatches",
            _o.GithubDisparo, corpo, ct);
        if (r.StatusCode == HttpStatusCode.Unauthorized) throw new GithubException("O GitHub recusou o token de disparo.");
        if (r.StatusCode == HttpStatusCode.Forbidden || r.StatusCode == HttpStatusCode.NotFound)
            throw new GithubException("O token de disparo não alcança o plugins-lock.yml (Actions: leitura e escrita no núcleo).");
        if (!r.IsSuccessStatusCode) throw new GithubException($"O GitHub respondeu {(int)r.StatusCode} ao disparo.");
    }

    public async Task<PrDoPainel?> PrDaOperacaoAsync(string operacao, CancellationToken ct)
    {
        if (!Uuid().IsMatch(operacao)) throw new GithubException("operação inválida");
        var j = await JsonDoNucleo($"/repos/{_o.Dono}/{_o.RepositorioNucleo}/pulls?state=all&head={_o.Dono}:painel/{operacao}&per_page=5", ct);
        foreach (var pr in j.EnumerateArray())
        {
            var mesclado = pr.TryGetProperty("merged_at", out var m) && m.ValueKind == JsonValueKind.String;
            return new PrDoPainel(pr.GetProperty("number").GetInt32(), Texto(pr, "state") == "open", mesclado);
        }
        return null;
    }

    public async Task<int?> PrAbertoDoPluginAsync(string id, CancellationToken ct)
    {
        var j = await JsonDoNucleo($"/repos/{_o.Dono}/{_o.RepositorioNucleo}/pulls?state=open&per_page=100", ct);
        foreach (var pr in j.EnumerateArray())
            if (Texto(pr, "body").Split('\n').Any(l => l.Trim() == "plugin: " + id)) return pr.GetProperty("number").GetInt32();
        return null;
    }

    private async Task<JsonElement> JsonDoNucleo(string caminho, CancellationToken ct)
    {
        if (!Ligado) throw new GithubException("Falta o token de leitura.");
        using var r = await Enviar(HttpMethod.Get, caminho, _o.GithubLeitura, null, ct);
        Conferir(r);
        try { return JsonDocument.Parse(await Corpo(r, ct)).RootElement; }
        catch (JsonException) { throw new GithubException("O GitHub respondeu algo ilegível."); }
    }

    private async Task<HttpResponseMessage> Enviar(HttpMethod metodo, string caminho, string token, string? corpo, CancellationToken ct)
    {
        if (!Uri.TryCreate(Base + caminho, UriKind.Absolute, out var url) || !UrlDoNucleoPermitida(metodo, url, _o.Dono, _o.RepositorioNucleo))
            throw new GithubException("Destino recusado.");
        var req = new HttpRequestMessage(metodo, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Trim());
        req.Headers.UserAgent.ParseAdd("hub-painel");
        req.Headers.Accept.ParseAdd("application/vnd.github+json");
        if (corpo is not null) req.Content = new StringContent(corpo, System.Text.Encoding.UTF8, "application/json");
        try { return await http.SendAsync(req, ct); }
        catch (HttpRequestException) { throw new GithubException("O GitHub não respondeu."); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new GithubException("O GitHub não respondeu a tempo."); }
    }

    private static string Texto(JsonElement e, string campo) =>
        e.TryGetProperty(campo, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private async Task<JsonElement> Json(string caminho, CancellationToken ct)
    {
        using var r = await Pedir(caminho, "application/vnd.github+json", ct);
        Conferir(r);
        try { return JsonDocument.Parse(await Corpo(r, ct)).RootElement; }
        catch (JsonException) { throw new GithubException("O GitHub respondeu algo ilegível."); }
    }

    private static void Conferir(HttpResponseMessage r)
    {
        if (r.StatusCode == HttpStatusCode.Unauthorized) throw new GithubException("O GitHub recusou o token de leitura.");
        if (!r.IsSuccessStatusCode) throw new GithubException($"O GitHub respondeu {(int)r.StatusCode}.");
    }

    private static async Task<string> Corpo(HttpResponseMessage r, CancellationToken ct)
    {
        try { return await r.Content.ReadAsStringAsync(ct); }
        catch (Exception e) when (e is HttpRequestException or IOException) { throw new GithubException("O GitHub não respondeu."); }
    }

    private async Task<HttpResponseMessage> Pedir(string caminho, string aceita, CancellationToken ct)
    {
        if (!Ligado) throw new GithubException("Falta o token de leitura.");
        if (!Uri.TryCreate(Base + caminho, UriKind.Absolute, out var url) || !UrlPermitida(url, _o.Dono))
            throw new GithubException("Destino recusado.");
        var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _o.GithubLeitura.Trim());
        req.Headers.UserAgent.ParseAdd("hub-painel");
        req.Headers.Accept.ParseAdd(aceita);
        // A mensagem da exceção original não sai daqui: pode repetir o pedido.
        try { return await http.SendAsync(req, ct); }
        catch (HttpRequestException) { throw new GithubException("O GitHub não respondeu."); }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested) { throw new GithubException("O GitHub não respondeu a tempo."); }
    }
}
