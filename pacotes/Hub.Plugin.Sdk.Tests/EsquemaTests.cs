using System.Data.Common;
using Hub.Plugin;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Hub.Plugin.Sdk.Tests;

/// <summary>
/// Specs 037 e 038: o esquema sai do modelo, sem migrações, no Postgres de <see cref="BancoDeTeste.Servidor"/>; cada
/// teste usa um schema próprio e o apaga no fim.
/// </summary>
public abstract class EsquemaTestes : IDisposable
{
    public class Nota
    {
        public string Id { get; set; } = "";
        public string UserId { get; set; } = "";
        public string Titulo { get; set; } = "";
        public bool Fixada { get; set; }
        public DateTime CriadaEm { get; set; }
        public int Ordem { get; set; }
    }

    public sealed class Ctx(DbContextOptions<Ctx> o) : DbContext(o)
    {
        protected override void OnModelCreating(ModelBuilder b)
        {
            b.ReferenciarUsuarios();
            b.Entity<Nota>(e =>
            {
                e.ToTable("ex_notas");
                e.HasIndex(n => n.UserId);
                e.HasOne<UsuarioRef>().WithMany().HasForeignKey(n => n.UserId);
            });
        }
    }

    protected abstract Ctx Contexto();
    protected abstract DbConnection Conexao();
    protected abstract string ContarColunas(string tabela);
    protected abstract string ListarTabelas { get; }
    public abstract void Dispose();

    protected object? Escalar(string sql)
    {
        using var c = Conexao();
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteScalar();
    }

    protected List<string> Tabelas()
    {
        using var c = Conexao();
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = ListarTabelas;
        using var r = cmd.ExecuteReader();
        var nomes = new List<string>();
        while (r.Read()) nomes.Add(r.GetString(0));
        return nomes;
    }

    protected void CriarUsers() => Escalar("CREATE TABLE users (\"Id\" TEXT NOT NULL PRIMARY KEY, \"Email\" TEXT)");

    [Fact]
    public void Banco_vazio_ganha_as_tabelas_do_modelo_menos_users()
    {
        CriarUsers();
        using var db = Contexto();
        Esquema.Garantir(db);
        Assert.Contains("ex_notas", Tabelas());
        Assert.Equal(2L, Convert.ToInt64(Escalar(ContarColunas("users"))));
        Assert.DoesNotContain(Tabelas(), t => t.StartsWith("__EFMigrationsHistory"));
    }

    [Fact]
    public void Subir_duas_vezes_nao_muda_nada()
    {
        CriarUsers();
        using (var db = Contexto()) Esquema.Garantir(db);
        var antes = Tabelas();
        Escalar("INSERT INTO users (\"Id\") VALUES ('u1')");
        using (var db = Contexto())
        {
            db.Add(new Nota { Id = "n1", UserId = "u1", Titulo = "a", CriadaEm = DateTime.UtcNow });
            db.SaveChanges();
        }
        using (var db = Contexto()) Esquema.Garantir(db);
        Assert.Equal(antes, Tabelas());
        Assert.Equal(1L, Convert.ToInt64(Escalar("SELECT count(*) FROM ex_notas")));
    }

    [Fact]
    public void Tabela_existente_ganha_as_colunas_que_faltam_sem_perder_linhas()
    {
        CriarUsers();
        Escalar("CREATE TABLE ex_notas (\"Id\" TEXT NOT NULL PRIMARY KEY, \"UserId\" TEXT NOT NULL)");
        Escalar("INSERT INTO ex_notas (\"Id\", \"UserId\") VALUES ('n1', 'u1')");
        using (var db = Contexto()) Esquema.Garantir(db);
        Assert.Equal(1L, Convert.ToInt64(Escalar("SELECT count(*) FROM ex_notas")));
        Assert.Equal(6L, Convert.ToInt64(Escalar(ContarColunas("ex_notas"))));
        using var db2 = Contexto();
        var n = db2.Set<Nota>().Single();
        Assert.False(n.Fixada);
        Assert.Equal(0, n.Ordem);
    }

    [Fact]
    public void Tabelas_de_fora_e_historicos_antigos_ficam_intactos()
    {
        CriarUsers();
        Escalar("CREATE TABLE outra (\"Id\" TEXT, \"X\" TEXT)");
        Escalar("INSERT INTO outra VALUES ('o1', 'x')");
        Escalar("CREATE TABLE \"__EFMigrationsHistory_ex\" (\"MigrationId\" TEXT, \"ProductVersion\" TEXT)");
        Escalar("INSERT INTO \"__EFMigrationsHistory_ex\" VALUES ('1_Inicial', '9')");
        using (var db = Contexto()) Esquema.Garantir(db);
        Assert.Equal(2L, Convert.ToInt64(Escalar(ContarColunas("outra"))));
        Assert.Equal(1L, Convert.ToInt64(Escalar("SELECT count(*) FROM outra")));
        Assert.Equal(1L, Convert.ToInt64(Escalar("SELECT count(*) FROM \"__EFMigrationsHistory_ex\"")));
    }

    [Fact]
    public void Script_nao_apaga_nem_altera_nada()
    {
        using var db = Contexto();
        var comandos = Esquema.Comandos(db).ToList();
        Assert.NotEmpty(comandos);
        Assert.All(comandos, c =>
        {
            Assert.DoesNotContain("DROP ", c, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("IF NOT EXISTS", c);
        });
    }
}

public sealed class EsquemaPostgresTests : EsquemaTestes
{
    private static readonly string Base = BancoDeTeste.Servidor;
    private readonly string _schema = $"t_{Guid.NewGuid():N}";
    private string Cs => new NpgsqlConnectionStringBuilder(Base) { SearchPath = _schema, Pooling = false }.ConnectionString;

    public EsquemaPostgresTests()
    {
        using var c = new NpgsqlConnection(Base);
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = $"CREATE SCHEMA \"{_schema}\"";
        cmd.ExecuteNonQuery();
    }

    protected override Ctx Contexto() => new(new DbContextOptionsBuilder<Ctx>().UseNpgsql(Cs).Options);
    protected override DbConnection Conexao() => new NpgsqlConnection(Cs);
    protected override string ContarColunas(string t) =>
        $"SELECT count(*) FROM information_schema.columns WHERE table_schema = current_schema() AND table_name = '{t}'";
    protected override string ListarTabelas =>
        "SELECT tablename FROM pg_tables WHERE schemaname = current_schema() UNION ALL " +
        "SELECT indexname FROM pg_indexes WHERE schemaname = current_schema() ORDER BY 1";

    public override void Dispose()
    {
        using var c = new NpgsqlConnection(Base);
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = $"DROP SCHEMA IF EXISTS \"{_schema}\" CASCADE";
        cmd.ExecuteNonQuery();
    }
}

public class ProvedorDoHubTests
{
    private sealed class C(DbContextOptions<C> o) : DbContext(o);

    [Fact]
    public void HUB_BANCO_do_Postgres_usa_o_Npgsql()
    {
        var o = new DbContextOptionsBuilder<C>().UsarBancoDoHub(new OpcoesDoHub { Id = "ex", Banco = "Host=postgres;Database=hub;Username=notas" });
        using var db = new C((DbContextOptions<C>)o.Options);
        Assert.Equal("Npgsql.EntityFrameworkCore.PostgreSQL", db.Database.ProviderName);
    }

    [Theory]
    [InlineData("/data/db/notas.db")]
    [InlineData("")]
    public void HUB_BANCO_fora_do_Postgres_recusa_subir(string banco)
    {
        // Spec 038, T019: o SQLite saiu no SDK 2.0.0; um arquivo no HUB_BANCO não pode virar banco vazio novo.
        var e = Assert.Throws<InvalidOperationException>(() =>
            new DbContextOptionsBuilder<C>().UsarBancoDoHub(new OpcoesDoHub { Id = "ex", Banco = banco }));
        Assert.Contains("Postgres", e.Message);
    }
}

public class BancoDeTesteTests
{
    [Fact]
    public void Cria_com_users_grava_usuario_e_apaga_no_fim()
    {
        string nome;
        using (var b = new BancoDeTeste())
        {
            b.CriarComUsuarios();
            var id = b.NovoUsuario();
            Assert.Equal(id, b.Escalar("SELECT \"Id\" FROM users"));
            nome = new NpgsqlConnectionStringBuilder(b.Conexao).Database!;
        }
        using var c = new NpgsqlConnection(BancoDeTeste.Servidor);
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = $"SELECT count(*) FROM pg_database WHERE datname = '{nome}'";
        Assert.Equal(0L, cmd.ExecuteScalar());
    }
}
