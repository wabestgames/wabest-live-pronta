using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace LivePronta.Core;

/// <summary>O instalador oficial do plugin, como o GitHub do autor informa.</summary>
public sealed record PacotePlugin(string Versao, string Arquivo, string Url, string Sha256, long Bytes)
{
    public string Tamanho => (Bytes / 1048576d).ToString("0.0", Formato.PtBr) + " MB";
}

/// <summary>
/// Baixa o instalador do obs-multi-rtmp direto do GitHub do autor, só depois do sim da pessoa.
/// O arquivo só é aceito se o tamanho e o SHA-256 forem os que o GitHub informa. Quem instala é a própria pessoa,
/// na janela do instalador: nada é instalado escondido nem para contornar a proteção do Windows.
/// </summary>
public sealed class InstaladorPlugin(HttpMessageHandler? rede = null)
{
    private const string Api = "https://api.github.com/repos/sorayuki/obs-multi-rtmp/releases/latest";
    private const string OrigemPermitida = "https://github.com/sorayuki/obs-multi-rtmp/releases/download/";
    private const long MaximoBytes = 50 * 1024 * 1024;

    private HttpClient Cliente()
    {
        var c = rede is null ? new HttpClient() : new HttpClient(rede, disposeHandler: false);
        c.Timeout = TimeSpan.FromSeconds(90);
        c.DefaultRequestHeaders.UserAgent.ParseAdd("WABEST-Live-Pronta/0.1");
        return c;
    }

    public async Task<PacotePlugin> ProcurarAsync(CancellationToken ct = default)
    {
        using var http = Cliente();
        return Ler(await http.GetStringAsync(Api, ct));
    }

    internal static PacotePlugin Ler(string json)
    {
        JsonNode? j;
        try { j = JsonNode.Parse(json); } catch (JsonException) { j = null; }
        foreach (var a in j?["assets"] as JsonArray ?? [])
        {
            var nome = (string?)a?["name"] ?? "";
            if (!nome.EndsWith("windows-x64-Installer.exe", StringComparison.OrdinalIgnoreCase)) continue;
            var url = (string?)a!["browser_download_url"] ?? ""; var sha = (string?)a["digest"] ?? ""; var bytes = (long?)a["size"] ?? 0;
            if (nome != Path.GetFileName(nome) || !url.StartsWith(OrigemPermitida, StringComparison.Ordinal)
                || !sha.StartsWith("sha256:", StringComparison.Ordinal) || sha.Length != 7 + 64 || bytes is <= 0 or > MaximoBytes) break;
            return new PacotePlugin((string?)j!["tag_name"] ?? "?", nome, url, sha[7..], bytes);
        }
        throw new InvalidOperationException("Não achei o instalador para Windows na página do plugin. Use o botão Abrir a página do plugin.");
    }

    /// <summary>Baixa para a pasta indicada e devolve o caminho. Se o arquivo não conferir, nada fica gravado.</summary>
    public async Task<string> BaixarAsync(PacotePlugin p, string pasta, CancellationToken ct = default)
    {
        using var http = Cliente();
        http.MaxResponseContentBufferSize = MaximoBytes;
        var dados = await http.GetByteArrayAsync(p.Url, ct);
        if (dados.LongLength != p.Bytes || !Convert.ToHexString(SHA256.HashData(dados)).Equals(p.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("O arquivo baixado não confere com o original e foi descartado. Tente de novo.");
        Directory.CreateDirectory(pasta);
        var arquivo = Path.Combine(pasta, p.Arquivo);
        await File.WriteAllBytesAsync(arquivo, dados, ct);
        // marca como "veio da internet", igual ao navegador, para o Windows fazer a verificação normal antes de abrir
        try { await File.WriteAllTextAsync(arquivo + ":Zone.Identifier", $"[ZoneTransfer]\r\nZoneId=3\r\nHostUrl={p.Url}\r\n", ct); }
        catch
        {
            File.Delete(arquivo);
            throw new InvalidOperationException("Não consegui preparar o arquivo para a verificação do Windows. Use o botão Abrir a página do plugin.");
        }
        return arquivo;
    }
}
