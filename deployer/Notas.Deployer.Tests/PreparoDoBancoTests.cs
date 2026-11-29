using System.Text.Json;
using Notas.Deployer;
using Npgsql;
using Xunit;

namespace Notas.Deployer.Tests;

/// <summary>
/// Spec 040, T016: o preparo do banco de um plug-in contra um Postgres de verdade (<c>HUB_PG_TESTE</c>; sem ela, o
/// Postgres local de <c>docker run -e POSTGRES_PASSWORD=teste -p 5432:5432 postgres:17-alpine</c>). Cada teste usa um
/// banco descartável com <c>nucleo.users</c> e papéis com nome próprio, apagados no fim.
/// </summary>
public sealed class PreparoDoBancoTests : IDisposable
{
    private static readonly string Servidor = Environment.GetEnvironmentVariable("HUB_PG_TESTE") is { Length: > 0 } s
        ? s
        : "Host=localhost;Port=5432;Username=postgres;Password=teste;Database=postgres";

    private readonly string _banco = $"t_{Guid.NewGuid():N}";
    private readonly string _id = "p" + Guid.NewGuid().ToString("N")[..8];
    private readonly string _outro = "o" + Guid.NewGuid().ToString("N")[..8];
    private readonly string _pasta = Directory.CreateTempSubdirectory("preparo-").FullName;
    private readonly List<string> _sqlEnviado = [];
    private readonly ConfiguracaoPlugins _cfg;
    /// <summary>Número da chamada ao psql (1, 2...) que deve falhar, para simular uma interrupção.</summary>
    private int _falharNaChamada;
    private int _chamadas;

    public PreparoDoBancoTests()
    {
        _cfg = new ConfiguracaoPlugins { Pasta = _pasta, ArquivoLock = Path.Combine(_pasta, "plugins.lock"), BancoNoHost = "/x" };
        Admin("postgres", $"CREATE DATABASE \"{_banco}\"");
        Admin(_banco, "CREATE SCHEMA nucleo; CREATE TABLE nucleo.users (\"Id\" text PRIMARY KEY);");
        // Um plug-in que já existia, com as permissões dele: o preparo de outro id não pode mexer nele.
        Admin(_banco, $"CREATE ROLE \"{_outro}\" LOGIN PASSWORD 'senha-do-outro'; CREATE SCHEMA \"{_outro}\" AUTHORIZATION \"{_outro}\";" +
                      $"GRANT USAGE ON SCHEMA nucleo TO \"{_outro}\";");
    }

    public void Dispose()
    {
        try { Admin("postgres", $"DROP DATABASE IF EXISTS \"{_banco}\" WITH (FORCE)"); } catch (PostgresException) { }
        foreach (var papel in new[] { _id, _outro })
            try { Admin("postgres", $"DROP ROLE IF EXISTS \"{papel}\""); } catch (PostgresException) { }
        try { Directory.Delete(_pasta, true); } catch (IOException) { }
    }

    private static string Conexao(string banco) =>
        new NpgsqlConnectionStringBuilder(Servidor) { Database = banco, Pooling = false }.ConnectionString;

    private static void Admin(string banco, string sql)
    {
        using var c = new NpgsqlConnection(Conexao(banco));
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private string? Escalar(string sql)
    {
        using var c = new NpgsqlConnection(Conexao(_banco));
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteScalar()?.ToString();
    }

    /// <summary>O <c>docker exec ... psql -At -c</c> do deployer, respondido pelo Postgres de teste.</summary>
    private Task<Resultado> DockerFalso(List<string> args, TimeSpan _)
    {
        var sql = args[args.IndexOf("-c") + 1];
        using var c = new NpgsqlConnection(Conexao(_banco));
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        using var r = cmd.ExecuteReader();
        var linhas = new List<string>();
        while (r.Read())
            linhas.Add(string.Join('|', Enumerable.Range(0, r.FieldCount).Select(i => r.GetValue(i) switch
            {
                bool b => b ? "t" : "f",
                var v => v.ToString(),
            })));
        return Task.FromResult(new Resultado(0, string.Join('\n', linhas), ""));
    }

    /// <summary>O psql pelo stdin, como superusuário no banco de teste; falha na chamada pedida.</summary>
    private Task<Resultado> PsqlFalso(string sql, TimeSpan _)
    {
        lock (_sqlEnviado) _sqlEnviado.Add(sql);
        if (Interlocked.Increment(ref _chamadas) == _falharNaChamada) return Task.FromResult(new Resultado(-1, "", "interrompido"));
        try
        {
            Admin(_banco, sql);
            return Task.FromResult(new Resultado(0, "", ""));
        }
        catch (PostgresException e) { return Task.FromResult(new Resultado(3, "", e.Message)); }
    }

    private PreparoDoBanco Preparo() => new(_cfg, new NpgsqlConnectionStringBuilder(Servidor).Host!, DockerFalso,
        PreparoDoBanco.ConectarPorTcp, PsqlFalso, _banco);

    private string ArquivoDoId => _cfg.ArquivoBanco(_id);
    private string SenhaDoArquivo => new NpgsqlConnectionStringBuilder(File.ReadAllText(ArquivoDoId).Trim()).Password!;
    private string? HashDaSenha => Escalar($"SELECT rolpassword FROM pg_authid WHERE rolname = '{_id}'");

    private static void TudoFeito(ResultadoDoPreparo r)
    {
        Assert.Null(r.Recusa);
        Assert.Equal(["papel:feita", "schema:feita", "permissoes:feita", "conexao:feita"], r.Etapas.Select(e => $"{e.Nome}:{e.Estado}"));
    }

    private bool Entra(string senha)
    {
        var b = new NpgsqlConnectionStringBuilder(Servidor) { Database = _banco, Username = _id, Password = senha, Pooling = false };
        return PreparoDoBanco.ConectarPorTcp(b.ConnectionString, default).GetAwaiter().GetResult();
    }

    [Fact]
    public async Task Sem_arquivo_e_sem_papel_cria_tudo()
    {
        TudoFeito(await Preparo().Preparar(_id, default));

        var b = new NpgsqlConnectionStringBuilder(File.ReadAllText(ArquivoDoId).Trim());
        Assert.Equal(_id, b.Username);
        Assert.Equal(_banco, b.Database);
        Assert.Equal(3, b.MaxPoolSize);
        if (!OperatingSystem.IsWindows())
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(ArquivoDoId));
        Assert.Equal(_id, Escalar($"SELECT pg_get_userbyid(nspowner) FROM pg_namespace WHERE nspname = '{_id}'"));
        Assert.Equal("True", Escalar($"SELECT has_column_privilege('{_id}', 'nucleo.users', 'Id', 'REFERENCES')"));
        Assert.Equal("False", Escalar($"SELECT has_table_privilege('{_id}', 'nucleo.users', 'SELECT')"));
        Assert.True(Entra(SenhaDoArquivo));
        var c = await Preparo().Conferir(_id, default);
        Assert.Equal(new PreparoConferido(true, true, _id, true, true, true), c);
    }

    [Fact]
    public async Task Com_arquivo_e_sem_papel_cria_o_papel_com_a_senha_do_arquivo()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ArquivoDoId)!);
        var host = new NpgsqlConnectionStringBuilder(Servidor).Host;
        File.WriteAllText(ArquivoDoId, $"Host={host};Port=5432;Database={_banco};Username={_id};Password=senha-que-ja-existia;Maximum Pool Size=3\n");
        TudoFeito(await Preparo().Preparar(_id, default));
        Assert.True(Entra("senha-que-ja-existia"));
    }

    [Fact]
    public async Task Com_arquivo_e_com_papel_nao_muda_a_senha()
    {
        TudoFeito(await Preparo().Preparar(_id, default));
        var hash = HashDaSenha;
        var arquivo = File.ReadAllText(ArquivoDoId);
        Admin(_banco, $"REVOKE REFERENCES (\"Id\") ON nucleo.users FROM \"{_id}\"");

        TudoFeito(await Preparo().Preparar(_id, default));
        Assert.Equal(hash, HashDaSenha);
        Assert.Equal(arquivo, File.ReadAllText(ArquivoDoId));
        Assert.Equal("True", Escalar($"SELECT has_column_privilege('{_id}', 'nucleo.users', 'Id', 'REFERENCES')"));
        Assert.DoesNotContain(_sqlEnviado, s => System.Text.RegularExpressions.Regex.IsMatch(s, "ALTER ROLE[^;]*PASSWORD",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase));
    }

    [Fact]
    public async Task Papel_sem_arquivo_e_recusado_sem_mexer_em_nada()
    {
        Admin(_banco, $"CREATE ROLE \"{_id}\" LOGIN PASSWORD 'feito-a-mao'");
        var r = await Preparo().Preparar(_id, default);
        Assert.NotNull(r.Recusa);
        Assert.False(File.Exists(ArquivoDoId));
        Assert.Empty(_sqlEnviado);
    }

    [Fact]
    public async Task Plugin_ativo_sem_arquivo_e_recusado()
    {
        File.WriteAllText(_cfg.ArquivoLock, $"{_id}: ghcr.io/victorsouzadev/hub-{_id}@abc1234\n");
        var r = await Preparo().Preparar(_id, default);
        Assert.Contains("plugins.lock", r.Recusa);
        Assert.False(File.Exists(ArquivoDoId));
        Assert.Null(Escalar($"SELECT rolname FROM pg_roles WHERE rolname = '{_id}'"));
    }

    [Theory]
    [InlineData(1)] // depois do arquivo, antes do papel
    [InlineData(2)] // depois do papel e do schema, antes das permissões
    public async Task Interrompido_em_cada_etapa_completa_na_repeticao(int chamada)
    {
        _falharNaChamada = chamada;
        var r = await Preparo().Preparar(_id, default);
        Assert.Contains(r.Etapas, e => e.Estado == "falhou");
        Assert.True(File.Exists(ArquivoDoId));

        _falharNaChamada = 0;
        TudoFeito(await Preparo().Preparar(_id, default));
        Assert.True(Entra(SenhaDoArquivo));
    }

    [Theory]
    [InlineData("postgres")]
    [InlineData("nucleo")]
    [InlineData("pg-qualquer")]
    [InlineData("Maiusculo")]
    public async Task Id_reservado_ou_invalido_nao_chega_ao_banco(string id)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Preparo().Preparar(id, default));
        Assert.Empty(_sqlEnviado);
    }

    [Fact]
    public async Task Dois_pedidos_juntos_criam_um_papel_e_uma_senha()
    {
        var p = Preparo();
        var rs = await Task.WhenAll(p.Preparar(_id, default), p.Preparar(_id, default));
        foreach (var r in rs) TudoFeito(r);
        Assert.Equal("1", Escalar($"SELECT count(*) FROM pg_roles WHERE rolname = '{_id}'"));
        Assert.Single(File.ReadAllLines(ArquivoDoId), l => l.Length > 0);
        Assert.True(Entra(SenhaDoArquivo));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(ArquivoDoId)!, "*.tmp"));
    }

    [Fact]
    public async Task Outros_papeis_ficam_iguais()
    {
        const string retrato = "SELECT string_agg(rolname || ':' || coalesce(rolpassword, '') || ':' || rolsuper || rolcanlogin || rolcreaterole, ',' ORDER BY rolname) FROM pg_authid WHERE rolname <> '{0}'";
        string Privilegios() => Escalar($"SELECT has_schema_privilege('{_outro}', 'nucleo', 'USAGE')::text || has_column_privilege('{_outro}', 'nucleo.users', 'Id', 'REFERENCES')::text || pg_get_userbyid(nspowner) FROM pg_namespace WHERE nspname = '{_outro}'")!;
        var antes = Escalar(string.Format(retrato, _id));
        var privilegiosAntes = Privilegios();

        TudoFeito(await Preparo().Preparar(_id, default));
        Assert.Equal(antes, Escalar(string.Format(retrato, _id)));
        Assert.Equal(privilegiosAntes, Privilegios());
    }

    [Fact]
    public async Task Senha_fora_da_resposta_e_SQL_sem_registro_no_log()
    {
        var r = await Preparo().Preparar(_id, default);
        var senha = SenhaDoArquivo;
        Assert.DoesNotContain(senha, JsonSerializer.Serialize(r));
        Assert.All(_sqlEnviado, s => Assert.StartsWith(PreparoDoBanco.SemRegistro, s));
        // A senha só vai no CREATE ROLE, e só uma vez.
        Assert.Single(_sqlEnviado, s => s.Contains(senha));

        // Falha com o motivo limpo: a saída do psql (que pode ecoar o SQL) não volta.
        Admin(_banco, $"DROP SCHEMA \"{_id}\" CASCADE; CREATE SCHEMA \"{_id}\" AUTHORIZATION \"{_outro}\"");
        var falha = await Preparo().Preparar(_id, default);
        Assert.Contains(falha.Etapas, e => e is { Nome: "schema", Estado: "falhou" });
        Assert.DoesNotContain(senha, JsonSerializer.Serialize(falha));
    }
}
