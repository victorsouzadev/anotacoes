using Microsoft.EntityFrameworkCore;
using Notas.Api.Data;
using Xunit;

namespace Notas.Api.Tests;

/// <summary>Specs 037 e 038: o núcleo cria as próprias tabelas pelo modelo, sem migrações, e não toca no que não é dele.</summary>
public class EsquemaNucleoTests : IDisposable
{
    private readonly Hub.Plugin.BancoDeTeste _banco = new();

    private AppDbContext Contexto() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(_banco.Criar()).Options);

    private object? Escalar(string sql) => _banco.Escalar(sql);

    private List<string> Tabelas() => _banco.Lista(
        "SELECT tablename::text FROM pg_tables WHERE schemaname = 'public' " +
        "UNION SELECT indexname::text FROM pg_indexes WHERE schemaname = 'public' ORDER BY 1");

    private long Colunas(string tabela) =>
        (long)Escalar($"SELECT count(*) FROM information_schema.columns WHERE table_schema = 'public' AND table_name = '{tabela}'")!;

    [Fact]
    public void Banco_vazio_ganha_todas_as_tabelas_do_modelo()
    {
        using var db = Contexto();
        Hub.Plugin.Esquema.Garantir(db);
        var tabelas = Tabelas();
        foreach (var t in db.Model.GetRelationalModel().Tables)
            Assert.Contains(t.Name, tabelas);
        Assert.DoesNotContain("__EFMigrationsHistory", tabelas);
    }

    [Fact]
    public void Subir_duas_vezes_nao_muda_nada()
    {
        using (var db = Contexto()) Hub.Plugin.Esquema.Garantir(db);
        var antes = Tabelas();
        Escalar("INSERT INTO users (\"Id\", \"Email\", \"PasswordHash\", \"CreatedAt\") VALUES ('u1', 'a@example.com', 'x', '2026-01-01Z')");
        using (var db = Contexto()) Hub.Plugin.Esquema.Garantir(db);
        Assert.Equal(antes, Tabelas());
        Assert.Equal(1L, Escalar("SELECT count(*) FROM users"));
    }

    [Fact]
    public void Tabela_existente_ganha_a_coluna_que_falta_sem_perder_linhas()
    {
        Escalar("CREATE TABLE core_plugins_estado (\"Id\" text NOT NULL PRIMARY KEY)");
        Escalar("INSERT INTO core_plugins_estado (\"Id\") VALUES ('notas')");
        using (var db = Contexto()) Hub.Plugin.Esquema.Garantir(db);
        Assert.Equal(1L, Escalar("SELECT count(*) FROM core_plugins_estado"));
        using var db2 = Contexto();
        var colunas = db2.Model.GetRelationalModel().Tables.Single(t => t.Name == "core_plugins_estado").Columns.Count();
        Assert.Equal((long)colunas, Colunas("core_plugins_estado"));
    }

    [Fact]
    public void Tabelas_dos_plugins_e_o_historico_antigo_ficam_intactos()
    {
        Escalar("CREATE TABLE notes (\"Id\" text, \"Titulo\" text)");
        Escalar("INSERT INTO notes VALUES ('n1', 'x')");
        Escalar("CREATE TABLE \"__EFMigrationsHistory\" (\"MigrationId\" text, \"ProductVersion\" text)");
        Escalar("INSERT INTO \"__EFMigrationsHistory\" VALUES ('20261121185722_ExtracaoNotas', '9')");
        using (var db = Contexto()) Hub.Plugin.Esquema.Garantir(db);
        Assert.Equal(2L, Colunas("notes"));
        Assert.Equal(1L, Escalar("SELECT count(*) FROM notes"));
        Assert.Equal(1L, Escalar("SELECT count(*) FROM \"__EFMigrationsHistory\""));
    }

    [Fact]
    public void Script_nao_apaga_nem_altera_nada()
    {
        using var db = Contexto();
        Assert.All(Hub.Plugin.Esquema.Comandos(db), c =>
        {
            Assert.DoesNotContain("DROP ", c, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("IF NOT EXISTS", c);
        });
    }

    public void Dispose() => _banco.Dispose();
}
