using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Hub.Plugin;

/// <summary>Só o <c>Id</c> de <c>users</c>, para as chaves estrangeiras: o plug-in não lê e-mail nem senha.</summary>
public class UsuarioRef
{
    public string Id { get; set; } = "";
}

/// <summary>Banco compartilhado do hub: o Postgres (spec 038), com histórico de migração próprio de cada plug-in.</summary>
public static class Dados
{
    /// <summary>
    /// Postgres do hub pelo <c>HUB_BANCO</c> (connection string do Npgsql, <c>Host=...</c>), com nova tentativa em
    /// falha passageira. O papel do plug-in já tem <c>search_path = &lt;id&gt;, nucleo</c>, então os nomes das tabelas
    /// não mudam. Com a retentativa, uma transação explícita do EF (<c>BeginTransaction</c>) tem de rodar dentro de
    /// <c>db.Database.CreateExecutionStrategy().ExecuteAsync(...)</c>. O SQLite saiu na versão 2.0.0 (spec 038, T019).
    /// </summary>
    public static DbContextOptionsBuilder UsarBancoDoHub(this DbContextOptionsBuilder o, OpcoesDoHub hub) =>
        EhPostgres(hub.Banco)
            ? o.UseNpgsql(hub.Banco, n => n
                .MigrationsHistoryTable("__EFMigrationsHistory_" + hub.Id)
                .EnableRetryOnFailure(5, TimeSpan.FromSeconds(2), null))
            : throw new InvalidOperationException(
                "HUB_BANCO precisa ser a conexão do Postgres do hub (Host=...;Database=hub;...). O SQLite saiu no SDK 2.0.0.");

    /// <summary>Se o banco do hub é o Postgres (connection string do Npgsql).</summary>
    public static bool EhPostgres(string banco) =>
        banco.Contains("Host=", StringComparison.OrdinalIgnoreCase);

    /// <summary>Mapeia <c>users</c> só com o Id, fora das migrações do plug-in.</summary>
    public static void ReferenciarUsuarios(this ModelBuilder b) =>
        b.Entity<UsuarioRef>(e =>
        {
            e.ToTable("users", t => t.ExcludeFromMigrations());
            e.HasKey(u => u.Id);
        });

    /// <summary>
    /// Tabelas do modelo fora do prefixo e das legadas do manifesto (a de usuários fica de fora). Use num teste do
    /// plug-in: a lista tem de ser vazia, senão o deployer recusa a versão (spec 031).
    /// </summary>
    public static IReadOnlyList<string> TabelasForaDoDono(IModel modelo, Manifesto m) =>
        modelo.GetEntityTypes()
            .Where(t => t.ClrType != typeof(UsuarioRef) && t.GetTableName() is not null)
            .Select(t => t.GetTableName()!)
            .Where(n => !n.StartsWith(m.Tabelas.Prefixo, StringComparison.OrdinalIgnoreCase)
                        && !(m.Tabelas.Legadas ?? []).Contains(n, StringComparer.OrdinalIgnoreCase))
            .Distinct().Order().ToList();
}
