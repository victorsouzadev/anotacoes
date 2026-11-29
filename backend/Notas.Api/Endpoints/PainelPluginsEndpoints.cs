using Hub.Plugin;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Notas.Api.Data;
using Notas.Api.Services.Painel;
using Notas.Api.Services.Sites;

namespace Notas.Api.Endpoints;

/// <summary>
/// Painel de plug-ins (spec 040, contracts/painel-api.md): sessão do hub e administrador. O token de MCP (outra audiência)
/// e o segredo de serviço dos plug-ins não passam pela autenticação, então a IA fica de fora (FR-013).
/// </summary>
public static class PainelPluginsEndpoints
{
    public static void MapPainelPluginsEndpoints(this IEndpointRouteBuilder app)
    {
        var raiz = app.MapGroup("/api/painel/plugins").RequireAuthorization();

        // Única rota aberta a toda conta com login: diz se o card aparece no hub.
        raiz.MapGet("/permissao", async (HttpContext http, AppDbContext db, IOptions<PainelOptions> o) =>
            Results.Ok(new { administrador = await Administra(http, db, o.Value) }));

        var g = raiz.MapGroup("").AddEndpointFilter(async (ctx, proximo) =>
        {
            var http = ctx.HttpContext;
            var db = http.RequestServices.GetRequiredService<AppDbContext>();
            var o = http.RequestServices.GetRequiredService<IOptions<PainelOptions>>().Value;
            return await Administra(http, db, o) ? await proximo(ctx) : Results.StatusCode(StatusCodes.Status403Forbidden);
        });

        g.MapGet("/", async (ListaDoPainel lista, CancellationToken ct) => Results.Ok(await lista.Listar(ct)));

        g.MapGet("/{id}/versoes", async (string id, ListaDoPainel lista, CancellationToken ct) =>
        {
            if (!RegrasDoManifesto.IdPermitido(id)) return Results.NotFound();
            try { return await lista.Versoes(id, ct) is { } v ? Results.Ok(v) : Results.NotFound(); }
            catch (Exception e) when (e is GithubException or DeployerException) { return Results.Json(new { falta = e.Message }, statusCode: 503); }
        });

        // Entregas 2 e 3 (US2 e US3): revisar não grava; executar só aceita o código da revisão.
        g.MapPost("/{id}/revisar", async (string id, PedidoDeRevisao? corpo, HttpContext http, OperacoesDoPainel ops, CancellationToken ct) =>
        {
            try { return Results.Ok(await ops.Revisar(http.User.UserId()!, id, corpo?.Acao, corpo?.Versao, ct)); }
            catch (RecusaDoPainel r) { return Results.Json(r.Corpo, statusCode: r.Status); }
        });

        g.MapPost("/{id}/executar", async (string id, PedidoDeExecucao? corpo, HttpContext http, OperacoesDoPainel ops, CancellationToken ct) =>
        {
            try
            {
                var op = await ops.Executar(http.User.UserId()!, id, corpo?.Confirmacao, corpo?.ConfirmaCongelado ?? false, ct);
                return Results.Accepted($"/api/painel/plugins/operacoes/{op.Id}", op);
            }
            catch (RecusaDoPainel r) { return Results.Json(r.Corpo, statusCode: r.Status); }
        });

        g.MapGet("/operacoes", async (string? id, int? limite, OperacoesDoPainel ops, CancellationToken ct) =>
            id is { Length: > 0 } && !RegrasDoManifesto.IdPermitido(id)
                ? Results.Ok(Array.Empty<OperacaoNaTela>())
                : Results.Ok(await ops.Listar(id, limite ?? 20, ct)));

        g.MapGet("/operacoes/{op}", async (string op, OperacoesDoPainel ops, CancellationToken ct) =>
            await ops.Obter(op, ct) is { } o ? Results.Ok(o) : Results.NotFound());
    }

    /// <summary>Só a ação e a versão: nunca imagem, caminho, SQL ou texto livre.</summary>
    public record PedidoDeRevisao(string? Acao, string? Versao);

    /// <summary>Só o código da revisão (e a segunda confirmação do congelado).</summary>
    public record PedidoDeExecucao(string? Confirmacao, bool? ConfirmaCongelado);

    private static async Task<bool> Administra(HttpContext http, AppDbContext db, PainelOptions o)
    {
        var id = http.User.UserId();
        // O e-mail vem do banco, não do token.
        var email = await db.Users.AsNoTracking().Where(u => u.Id == id).Select(u => u.Email).FirstOrDefaultAsync(http.RequestAborted);
        return o.Administra(email);
    }
}
