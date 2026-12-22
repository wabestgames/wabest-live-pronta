using System.Diagnostics;

namespace LivePronta.Core;

/// <summary>
/// Mede o upload enviando dados aleatórios (sem nenhuma informação da pessoa) ao teste de velocidade da Cloudflare.
/// O resultado é aproximado e um pouco conservador, o que é bom para não sugerir mais do que a rede aguenta.
/// </summary>
public static class TesteUpload
{
    private const string Endereco = "https://speed.cloudflare.com/__up";
    private const int TamanhoBloco = 2 * 1024 * 1024;
    private const int Conexoes = 4;

    public static async Task<double> MedirMbpsAsync(TimeSpan duracao, CancellationToken ct = default)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("WABEST-Live-Pronta/0.1");

        var bloco = new byte[TamanhoBloco];
        Random.Shared.NextBytes(bloco);

        // Aquecimento: abre a conexão segura antes de começar a contar o tempo.
        await EnviarAsync(http, new byte[64 * 1024], ct);

        long enviados = 0;
        var relogio = Stopwatch.StartNew();
        var tarefas = Enumerable.Range(0, Conexoes).Select(async _ =>
        {
            while (relogio.Elapsed < duracao)
            {
                await EnviarAsync(http, bloco, ct);
                Interlocked.Add(ref enviados, bloco.Length);
            }
        });
        await Task.WhenAll(tarefas);
        return enviados * 8d / relogio.Elapsed.TotalSeconds / 1_000_000d;
    }

    private static async Task EnviarAsync(HttpClient http, byte[] dados, CancellationToken ct)
    {
        using var conteudo = new ByteArrayContent(dados);
        using var resposta = await http.PostAsync(Endereco, conteudo, ct);
        resposta.EnsureSuccessStatusCode();
    }
}
