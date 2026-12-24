using System.Net;
using System.Security.Cryptography;
using LivePronta.Core;

namespace LivePronta.Core.Tests;

public sealed class InstaladorPluginTests : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "wabest-teste-plugin-" + Guid.NewGuid().ToString("N"));
    public void Dispose() { try { Directory.Delete(_pasta, true); } catch { } }

    private sealed class RedeFalsa(byte[] corpo) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(corpo) });
    }

    private const string Base = "https://github.com/sorayuki/obs-multi-rtmp/releases/download/0.7.4.5/";
    private static string Json(string url, string digest) => $$"""
        {"tag_name":"0.7.4.5","assets":[
          {"name":"obs-multi-rtmp-0.7.4.5-macos-universal.pkg","size":4581848,"digest":"sha256:x","browser_download_url":"{{Base}}a.pkg"},
          {"name":"obs-multi-rtmp-0.7.4.5-windows-x64.zip","size":2349918,"digest":"sha256:x","browser_download_url":"{{Base}}a.zip"},
          {"name":"obs-multi-rtmp-0.7.4.5-windows-x64-Installer.exe","size":1518628,"digest":"{{digest}}","browser_download_url":"{{url}}"}]}
        """;
    private const string Digest = "sha256:257188fea65d8c1d5b71ed208de561804ce7ae636af85fa48370a7d27d19ce03";

    [Fact]
    public void Escolhe_o_instalador_do_Windows()
    {
        var p = InstaladorPlugin.Ler(Json(Base + "obs-multi-rtmp-0.7.4.5-windows-x64-Installer.exe", Digest));
        Assert.Equal(("0.7.4.5", "obs-multi-rtmp-0.7.4.5-windows-x64-Installer.exe", 1518628L), (p.Versao, p.Arquivo, p.Bytes));
        Assert.Equal(Digest[7..], p.Sha256);
        Assert.Equal("1,4 MB", p.Tamanho);
    }

    [Theory]
    [InlineData("https://outro-site.com/plugin-windows-x64-Installer.exe", Digest)]
    [InlineData(Base + "x.exe", "")]
    public void Recusa_outra_origem_ou_arquivo_sem_codigo_de_conferencia(string url, string digest) =>
        Assert.Throws<InvalidOperationException>(() => InstaladorPlugin.Ler(Json(url, digest)));

    [Theory]
    [InlineData("{}")]
    [InlineData("<html>erro</html>")]
    public void Resposta_estranha_vira_aviso_claro(string json) =>
        Assert.Contains("Abrir a página", Assert.Throws<InvalidOperationException>(() => InstaladorPlugin.Ler(json)).Message);

    [Fact]
    public async Task Grava_so_se_o_arquivo_conferir_e_marca_que_veio_da_internet()
    {
        byte[] dados = [1, 2, 3, 4];
        var certo = new PacotePlugin("1", "p-Installer.exe", Base + "p", Convert.ToHexString(SHA256.HashData(dados)).ToLowerInvariant(), 4);
        var inst = new InstaladorPlugin(new RedeFalsa(dados));

        await Assert.ThrowsAsync<InvalidOperationException>(() => inst.BaixarAsync(certo with { Sha256 = new string('0', 64) }, _pasta));
        Assert.False(File.Exists(Path.Combine(_pasta, "p-Installer.exe")));

        var arq = await inst.BaixarAsync(certo, _pasta);
        Assert.Equal(dados, File.ReadAllBytes(arq));
        Assert.Contains("ZoneId=3", File.ReadAllText(arq + ":Zone.Identifier"));
    }
}
