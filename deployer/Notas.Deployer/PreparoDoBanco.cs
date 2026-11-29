using System.Security.Cryptography;
using Npgsql;

namespace Notas.Deployer;

/// <summary>O que já existe do banco de um plug-in (spec 040). Sem senha nem conexão: só sim, não e o dono do schema.</summary>
/// <param name="Conecta">Nulo enquanto faltar o papel ou o arquivo de conexão.</param>
public record PreparoConferido(bool Papel, bool Schema, string? DonoDoSchema, bool Conexao, bool Permissoes, bool? Conecta);

/// <summary>Uma etapa do preparo: <c>papel</c>, <c>schema</c>, <c>permissoes</c> ou <c>conexao</c>; o motivo nunca traz senha nem SQL.</summary>
public record EtapaDoPreparo(string Nome, string Estado, string? Detalhe = null);

/// <param name="Recusa">Preenchido quando nada foi feito (409): papel sem arquivo, ou plug-in ativo sem arquivo.</param>
public record ResultadoDoPreparo(List<EtapaDoPreparo> Etapas, string? Recusa = null);

/// <summary>Conferência só de leitura do banco de um plug-in (spec 040, R2 e R3).</summary>
/// <param name="psql">Roda SQL como o superusuário no banco do hub, mandado pelo stdin (nunca na linha de comando).</param>
/// <param name="banco">Banco do hub; nos testes, um banco descartável.</param>
public class PreparoDoBanco(ConfiguracaoPlugins cfg, string containerPostgres, Func<List<string>, TimeSpan, Task<Resultado>> docker,
    Func<string, CancellationToken, Task<bool>> conectar, Func<string, TimeSpan, Task<Resultado>>? psql = null, string banco = "hub")
{
    private static readonly SemaphoreSlim Um = new(1, 1);

    public static List<string> ComandoPsql(string container, string banco, string sql) =>
        ["exec", container, "psql", "-U", "postgres", "-d", banco, "-X", "-At", "-v", "ON_ERROR_STOP=1", "-c", sql];

    /// <summary>Só recebe id que passou em <see cref="RegrasDoManifesto.IdPermitido"/>: sem aspas nem barra no literal.</summary>
    public static string SqlConferir(string id) => $"""
        SELECT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{id}'),
               coalesce((SELECT pg_get_userbyid(nspowner) FROM pg_namespace WHERE nspname = '{id}'), ''),
               CASE WHEN EXISTS (SELECT 1 FROM pg_roles WHERE rolname = '{id}') AND to_regclass('nucleo.users') IS NOT NULL
                    THEN has_schema_privilege('{id}', 'nucleo', 'USAGE') AND has_column_privilege('{id}', 'nucleo.users', 'Id', 'REFERENCES')
                    ELSE false END
        """;

    /// <summary>Nulo quando o Postgres não respondeu.</summary>
    public async Task<PreparoConferido?> Conferir(string id, CancellationToken ct)
    {
        if (!RegrasDoManifesto.IdPermitido(id)) throw new ArgumentException("id inválido", nameof(id));
        var r = await docker(ComandoPsql(containerPostgres, banco, SqlConferir(id)), TimeSpan.FromSeconds(8));
        var c = r.Saida.Trim().Split('|');
        if (r.Codigo != 0 || c.Length != 3) return null;
        var papel = c[0] == "t";
        var dono = c[1].Length > 0 ? c[1] : null;
        var conexao = LerConexao(id);
        bool? conecta = papel && conexao is not null ? await Conecta(id, conexao, ct) : null;
        return new PreparoConferido(papel, dono is not null, dono, conexao is not null, c[2] == "t", conecta);
    }

    /// <summary>
    /// Executa o R3 (spec 040): arquivo → papel e schema → permissões → teste de conexão. Repetir completa o que falta e
    /// nunca muda a senha. Uma chamada por vez, entre todos os ids.
    /// </summary>
    public async Task<ResultadoDoPreparo> Preparar(string id, CancellationToken ct)
    {
        if (!RegrasDoManifesto.IdPermitido(id)) throw new ArgumentException("id inválido", nameof(id));
        if (psql is null) throw new InvalidOperationException("preparo sem o psql do deployer");
        await Um.WaitAsync(ct);
        try { return await PrepararSozinho(id, ct); }
        finally { Um.Release(); }
    }

    private async Task<ResultadoDoPreparo> PrepararSozinho(string id, CancellationToken ct)
    {
        var etapas = new List<EtapaDoPreparo>();
        ResultadoDoPreparo Parar(string nome, string motivo)
        {
            etapas.Add(new(nome, "falhou", motivo));
            return new(etapas);
        }

        var antes = await Conferir(id, ct);
        if (antes is null) return Parar("papel", "o Postgres não respondeu");
        var conexao = LerConexao(id);
        if (conexao is null && antes.Papel)
            return new(etapas, "o papel existe sem o arquivo de conexão: foi criado à mão e a senha é desconhecida");
        if (conexao is null && AtivoNoRegistro(id))
            return new(etapas, "o plug-in está ligado no plugins.lock sem banco próprio: criar a conexão agora mudaria o banco dele");

        // 1. Arquivo primeiro: uma interrupção depois dele deixa um papel com senha conhecida.
        string? senha;
        if (conexao is null)
        {
            senha = NovaSenha();
            conexao = new NpgsqlConnectionStringBuilder
            {
                Host = containerPostgres, Port = 5432, Database = banco, Username = id, Password = senha, MaxPoolSize = 3,
            }.ConnectionString;
            if (!GravarArquivoNovo(id, conexao)) return Parar("conexao", "o arquivo de conexão não pôde ser gravado");
            conexao = LerConexao(id) ?? conexao;
            if (!SenhaDoArquivo(id, conexao, out senha)) return Parar("conexao", "o arquivo de conexão não é deste plug-in");
        }
        else if (!SenhaDoArquivo(id, conexao, out senha)) return Parar("conexao", "o arquivo de conexão não é deste plug-in");

        // 2. Papel e schema. CREATE ROLE só quando ele não existe: nunca há ALTER ROLE ... PASSWORD.
        var criar = antes.Papel ? "" : $"CREATE ROLE \"{id}\" LOGIN PASSWORD '{senha!.Replace("'", "''")}';\n";
        var sql = SemRegistro + criar +
            $"CREATE SCHEMA IF NOT EXISTS \"{id}\" AUTHORIZATION \"{id}\";\n" +
            $"ALTER ROLE \"{id}\" IN DATABASE \"{banco}\" SET search_path = \"{id}\", nucleo;\n" +
            $"GRANT CONNECT ON DATABASE \"{banco}\" TO \"{id}\";\n";
        if (await Rodar(sql) is { } erro) return Parar("papel", erro);
        var depois = await Conferir(id, ct);
        if (depois is not { Papel: true }) return Parar("papel", "o papel não apareceu no Postgres");
        etapas.Add(new("papel", "feita"));
        if (depois.DonoDoSchema != id) return Parar("schema", "o schema existe com outro dono");
        etapas.Add(new("schema", "feita"));

        // 3. Permissões do postgres-hub.sh para um id.
        if (await Rodar(SemRegistro +
                $"GRANT USAGE ON SCHEMA nucleo TO \"{id}\";\n" +
                $"GRANT REFERENCES (\"Id\") ON nucleo.users TO \"{id}\";\n") is { } erroPermissao)
            return Parar("permissoes", erroPermissao);
        etapas.Add(new("permissoes", "feita"));

        // 4. Teste de conexão pelo próprio deployer, por TCP, com a conexão do arquivo.
        if (!await Conecta(id, conexao, ct)) return Parar("conexao", "a conexão do arquivo não entrou no Postgres");
        etapas.Add(new("conexao", "feita"));
        return new(etapas);
    }

    /// <summary>Sem registro de comando nem de erro com o texto: a senha do CREATE ROLE não vai para o log do Postgres.</summary>
    public const string SemRegistro =
        "SET log_statement = 'none'; SET log_min_error_statement = 'panic'; SET log_min_duration_statement = -1;\n";

    /// <summary>Nulo quando deu certo; senão um motivo sem a saída do psql (que poderia ecoar o SQL).</summary>
    private async Task<string?> Rodar(string sql)
    {
        var r = await psql!(sql, TimeSpan.FromSeconds(15));
        return r.Codigo == 0 ? null : r.Codigo == -1 ? "o Postgres não respondeu a tempo" : $"o Postgres recusou o comando (código {r.Codigo})";
    }

    private bool AtivoNoRegistro(string id)
    {
        try { return File.Exists(cfg.ArquivoLock) && Plugins.LerLock(File.ReadAllText(cfg.ArquivoLock)).Any(e => e.Id == id && e.Ativo); }
        catch (IOException) { return true; }
    }

    private static string NovaSenha() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>Num temporário (600) e movido sem sobrescrever: outro arquivo que apareceu no meio vence.</summary>
    private bool GravarArquivoNovo(string id, string conexao)
    {
        var destino = cfg.ArquivoBanco(id);
        Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
        var tmp = destino + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var opcoes = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows()) opcoes.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            using (var f = new FileStream(tmp, opcoes))
            using (var w = new StreamWriter(f)) w.Write(conexao + "\n");
            File.Move(tmp, destino, overwrite: false);
            return true;
        }
        catch (IOException) { return File.Exists(destino); }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }

    private static bool SenhaDoArquivo(string id, string conexao, out string? senha)
    {
        senha = null;
        try
        {
            var b = new NpgsqlConnectionStringBuilder(conexao);
            senha = b.Password;
            return b.Username == id && !string.IsNullOrEmpty(senha);
        }
        catch (ArgumentException) { return false; }
    }

    private string? LerConexao(string id)
    {
        try { return File.Exists(cfg.ArquivoBanco(id)) && File.ReadAllText(cfg.ArquivoBanco(id)).Trim() is { Length: > 0 } t ? t : null; }
        catch (IOException) { return null; }
    }

    private async Task<bool> Conecta(string id, string conexao, CancellationToken ct)
    {
        try
        {
            // Conexão de outro papel não vale para este plug-in.
            var b = new NpgsqlConnectionStringBuilder(conexao) { Pooling = false, Timeout = 4, CommandTimeout = 4 };
            return b.Username == id && await conectar(b.ConnectionString, ct);
        }
        catch (ArgumentException) { return false; }
    }

    /// <summary>Por TCP, porque o socket local do Postgres não confere senha.</summary>
    public static async Task<bool> ConectarPorTcp(string conexao, CancellationToken ct)
    {
        try
        {
            await using var c = new NpgsqlConnection(conexao);
            await c.OpenAsync(ct);
            return true;
        }
        catch (Exception e) when (e is NpgsqlException or TimeoutException or System.Net.Sockets.SocketException) { return false; }
    }
}
