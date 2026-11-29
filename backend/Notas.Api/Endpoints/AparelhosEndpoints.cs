using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Notas.Api.Auth;
using Notas.Api.Data;
using Notas.Api.Dtos;
using Notas.Api.Services.Auth;

namespace Notas.Api.Endpoints;

/// <summary>Aparelhos confiáveis (spec 043): refazer a sessão sem senha e gerenciar os aparelhos da conta.</summary>
public static class AparelhosEndpoints
{
    public static void MapAparelhosEndpoints(this IEndpointRouteBuilder app)
    {
        // Sem login: a credencial do aparelho é a prova. Mesmo limite de tentativas do login.
        app.MapPost("/api/auth/aparelho", async (AparelhoRequest req, AppDbContext db, TokenService tokens,
            ChavesDeAssinatura chaves, Aparelhos aparelhos) =>
        {
            var a = await aparelhos.Conferir(req.DeviceToken);
            var user = a is null ? null : await db.Users.FirstOrDefaultAsync(u => u.Id == a.UsuarioId);
            if (a is null || user is null || !Selo.Confere(chaves, user))
                return Results.Json(new { error = "Aparelho não autorizado." }, statusCode: 401);
            var resposta = await AuthEndpoints.IssueTokens(user, db, tokens, aparelhoId: a.Id);
            await aparelhos.Usado(a.Id);
            return Results.Ok(resposta);
        }).RequireRateLimiting("auth");

        var grupo = app.MapGroup("/api/core/aparelhos").RequireAuthorization();

        grupo.MapGet("", async (ClaimsPrincipal u, Aparelhos aparelhos) =>
        {
            var atual = u.FindFirstValue(Aparelhos.Claim);
            var lista = await aparelhos.Ativos(UsuarioId(u)!);
            return Results.Ok(lista.OrderByDescending(a => a.Id == atual)
                .Select(a => new { a.Id, a.Nome, a.Tipo, a.CriadoEm, a.UltimoUso, Atual = a.Id == atual }));
        });

        grupo.MapPatch("/{id}", async (string id, RenomearAparelhoDto dto, ClaimsPrincipal u, AppDbContext db, Aparelhos aparelhos) =>
        {
            var a = (await aparelhos.Ativos(UsuarioId(u)!)).FirstOrDefault(x => x.Id == id);
            if (a is null) return Results.NotFound(new { error = "Aparelho não encontrado." });
            var bruto = dto.Nome?.Trim() ?? "";
            var nome = NomeDeAparelho.Limpar(bruto);
            if (nome is null || bruto.Length > NomeDeAparelho.Maximo)
                return Results.BadRequest(new { error = $"O nome precisa ter de 1 a {NomeDeAparelho.Maximo} caracteres." });
            a.Nome = nome;
            await db.SaveChangesAsync();
            return Results.NoContent();
        });

        grupo.MapDelete("/{id}", async (string id, ClaimsPrincipal u, Aparelhos aparelhos) =>
        {
            var a = (await aparelhos.Ativos(UsuarioId(u)!)).FirstOrDefault(x => x.Id == id);
            if (a is null) return Results.NotFound(new { error = "Aparelho não encontrado." });
            await aparelhos.Revogar(a);
            return Results.NoContent();
        });

        // Numa sessão sem aparelho (app antigo) não há "este": revoga todos.
        grupo.MapPost("/revogar-outros", async (ClaimsPrincipal u, Aparelhos aparelhos) =>
        {
            var atual = u.FindFirstValue(Aparelhos.Claim);
            var outros = (await aparelhos.Ativos(UsuarioId(u)!)).Where(a => a.Id != atual).ToList();
            foreach (var a in outros) await aparelhos.Revogar(a);
            return Results.Ok(new { revogados = outros.Count });
        });
    }

    private static string? UsuarioId(ClaimsPrincipal u) =>
        u.FindFirstValue(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Sub) ?? u.FindFirstValue(ClaimTypes.NameIdentifier);
}

public record RenomearAparelhoDto(string? Nome);
