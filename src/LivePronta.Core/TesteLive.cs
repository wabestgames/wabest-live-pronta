using System.Globalization;
using System.Text.RegularExpressions;

namespace LivePronta.Core;

/// <summary>
/// Uma sessão do OBS: do primeiro "Start" até a transmissão E a gravação pararem.
/// As linhas de perda ("Video stopped… skipped", "lagged", "dropped") só existem no log quando a perda é maior que zero:
/// num teste perfeito nenhuma delas aparece, então o fim da sessão vem dos marcos "Stop".
/// </summary>
public sealed class SessaoObs
{
    public bool Transmitiu { get; internal set; }
    public bool Gravou { get; internal set; }
    public TimeSpan? Inicio { get; internal set; }
    public TimeSpan? Fim { get; internal set; }
    public bool Encerrada { get; internal set; }

    /// <summary>Pior saída: quadros atrasados na renderização / tentados.</summary>
    public long Renderizacao, RenderizacaoTotal;
    /// <summary>Pior codificador: quadros pulados / total.</summary>
    public long Codificacao, CodificacaoTotal;
    /// <summary>Pior saída de rede: quadros perdidos / total enviado. Sem linha de perda = 0.</summary>
    public long Rede, RedeTotal;
    /// <summary>Quantas saídas do plugin Multiple RTMP enviaram vídeo de verdade nesta sessão.</summary>
    public int SaidasAdicionais { get; internal set; }

    internal bool TransmitindoAgora, GravandoAgora;

    public TimeSpan Duracao => Inicio is { } i && Fim is { } f ? (f >= i ? f - i : f + TimeSpan.FromDays(1) - i) : TimeSpan.Zero;
    public static double Pct(long n, long t) => t <= 0 ? 0 : 100.0 * n / t;
}

/// <summary>Lê o log do OBS. Os números do resumo que o OBS escreve ao parar já valem só para aquela sessão,
/// então o relatório conta só o período do teste (e não desde a abertura do OBS, como a janela Estatísticas).</summary>
public static partial class LeitorLogObs
{
    [GeneratedRegex(@"^(\d\d):(\d\d):(\d\d)\.(\d{3}): (.*)$")] private static partial Regex Linha();
    [GeneratedRegex(@"^==== (Streaming|Recording) (Start|Stop) =")] private static partial Regex Marco();
    [GeneratedRegex(@"^Output '(.+)': Total frames output: (\d+)(?: \((\d+) attempted\))?")] private static partial Regex Total();
    [GeneratedRegex(@"^Output '(.+)': Total drawn frames: \d+ \((\d+) attempted\)")] private static partial Regex Tentados();
    [GeneratedRegex(@"^Output '(.+)': Number of lagged frames due to rendering lag/stalls: (\d+)")] private static partial Regex Atrasados();
    [GeneratedRegex(@"^Output '(.+)': Number of dropped frames due to insufficient bandwidth/connection stalls: (\d+)")] private static partial Regex Perdidos();
    [GeneratedRegex(@"^Video stopped, number of skipped frames due to encoding lag: (\d+)/(\d+)")] private static partial Regex Pulados();

    /// <summary>Nome que o plugin obs-multi-rtmp dá às saídas dele no log.</summary>
    public const string SaidaDoPlugin = "multi-output";

    public static string PastaLogs(string pastaObs) => Path.Combine(pastaObs, "logs");

    /// <summary>O log mais recente (o OBS escreve um por abertura), lido mesmo com o OBS aberto.</summary>
    public static string? LogMaisRecente(string pastaObs, DateTime? alteradoDepoisDe = null)
    {
        var d = new DirectoryInfo(PastaLogs(pastaObs));
        if (!d.Exists) return null;
        var f = d.GetFiles("*.txt").OrderByDescending(x => x.LastWriteTime).FirstOrDefault();
        return f is null || (alteradoDepoisDe is { } t && f.LastWriteTime < t) ? null : f.FullName;
    }

    public static IReadOnlyList<string> LerLinhas(string arquivo)
    {
        using var fs = new FileStream(arquivo, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var r = new StreamReader(fs);
        var l = new List<string>();
        while (r.ReadLine() is { } s) l.Add(s);
        return l;
    }

    public static IReadOnlyList<SessaoObs> Sessoes(IEnumerable<string> linhas)
    {
        var lista = new List<SessaoObs>();
        SessaoObs? s = null;
        var tentados = new Dictionary<string, long>();
        var totais = new Dictionary<string, long>();

        foreach (var bruta in linhas)
        {
            var m = Linha().Match(bruta);
            if (!m.Success) continue;
            var hora = new TimeSpan(0, int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value), int.Parse(m.Groups[4].Value));
            var t = m.Groups[5].Value;

            if (Marco().Match(t) is { Success: true } mk)
            {
                if (mk.Groups[2].Value == "Start")
                {
                    if (s is null || s.Encerrada) { s = new SessaoObs { Inicio = hora }; lista.Add(s); tentados.Clear(); totais.Clear(); }
                    if (mk.Groups[1].Value == "Streaming") s.Transmitiu = s.TransmitindoAgora = true; else s.Gravou = s.GravandoAgora = true;
                }
                else if (s is not null)
                {
                    if (mk.Groups[1].Value == "Streaming") s.TransmitindoAgora = false; else s.GravandoAgora = false;
                    if (!s.Encerrada) s.Fim = hora;
                    if (!s.TransmitindoAgora && !s.GravandoAgora) s.Encerrada = true;
                }
                continue;
            }
            if (s is null) continue;

            if (Tentados().Match(t) is { Success: true } a) tentados[a.Groups[1].Value] = long.Parse(a.Groups[2].Value);
            else if (Total().Match(t) is { Success: true } b) {
                var enviados = long.Parse(b.Groups[2].Value);
                totais[b.Groups[1].Value] = b.Groups[3].Success ? long.Parse(b.Groups[3].Value) : enviados;
                if (b.Groups[1].Value == SaidaDoPlugin && enviados > 0) s.SaidasAdicionais++;
            }
            else if (Atrasados().Match(t) is { Success: true } c)
            {
                var n = long.Parse(c.Groups[2].Value);
                var tot = tentados.GetValueOrDefault(c.Groups[1].Value, totais.GetValueOrDefault(c.Groups[1].Value));
                if (SessaoObs.Pct(n, tot) >= SessaoObs.Pct(s.Renderizacao, s.RenderizacaoTotal)) { s.Renderizacao = n; s.RenderizacaoTotal = tot; }
            }
            else if (Perdidos().Match(t) is { Success: true } d)
            {
                var n = long.Parse(d.Groups[2].Value);
                var tot = totais.GetValueOrDefault(d.Groups[1].Value);
                if (SessaoObs.Pct(n, tot) >= SessaoObs.Pct(s.Rede, s.RedeTotal)) { s.Rede = n; s.RedeTotal = tot; }
            }
            else if (Pulados().Match(t) is { Success: true } e)
            {
                var (n, tot) = (long.Parse(e.Groups[1].Value), long.Parse(e.Groups[2].Value));
                if (SessaoObs.Pct(n, tot) >= SessaoObs.Pct(s.Codificacao, s.CodificacaoTotal)) { s.Codificacao = n; s.CodificacaoTotal = tot; }
                s.Encerrada = true;
                s.Fim ??= hora;
            }
        }
        return lista;
    }

    /// <summary>A última sessão do log (o teste que a pessoa acabou de fazer). Pode ainda estar em andamento.</summary>
    public static SessaoObs? UltimaSessao(IEnumerable<string> linhas) => Sessoes(linhas).LastOrDefault();
}

public enum ResultadoTeste { Aprovado, Reprovado, Inconclusivo }

public sealed record LinhaRelatorio(string Tipo, double Porcento, bool Medido, bool Ok, string Explicacao);

public sealed record RelatorioTeste(ResultadoTeste Resultado, string Titulo, TimeSpan Duracao, IReadOnlyList<LinhaRelatorio> Linhas,
    IReadOnlyList<string> Sugestoes, int? QualidadeSugerida);

public static class RegrasTeste
{
    /// <summary>Limite de cada tipo de perda (renderização, codificação e rede, cada um por si, não a soma).</summary>
    public const double LimitePorcento = 1.0;
    public static readonly TimeSpan DuracaoMinima = TimeSpan.FromSeconds(100);

    public static RelatorioTeste Avaliar(SessaoObs? s, int qualidadeAtual, int plataformasAdicionais = 0)
    {
        if (s is null)
            return new(ResultadoTeste.Inconclusivo, "Nenhum teste encontrado no log do OBS", TimeSpan.Zero, [],
                ["Abra o OBS, clique em Iniciar transmissão (ou Gravar), espere 2 minutos e clique em Parar. Depois volte aqui."], null);
        if (!s.Encerrada)
            return new(ResultadoTeste.Inconclusivo, "O teste ainda não terminou", TimeSpan.Zero, [],
                ["O OBS ainda está transmitindo ou gravando. Pare a transmissão e também a gravação no OBS e clique em Ver resultado de novo."], null);

        var pt = Formato.PtBr;
        string P(double v) => v.ToString("0.0", pt) + "%";
        var rend = SessaoObs.Pct(s.Renderizacao, s.RenderizacaoTotal);
        var cod = SessaoObs.Pct(s.Codificacao, s.CodificacaoTotal);
        var rede = SessaoObs.Pct(s.Rede, s.RedeTotal);
        LinhaRelatorio Medida(string tipo, double pct, long n, string oque) =>
            new(tipo, pct, true, pct < LimitePorcento, string.Create(pt, $"{P(pct)} · {n:N0} quadros {oque}"));
        var linhas = new List<LinhaRelatorio>
        {
            Medida("Renderização (o PC desenhando as cenas)", rend, s.Renderizacao, "atrasados"),
            Medida("Codificação (a placa transformando em vídeo)", cod, s.Codificacao, "pulados"),
            s.Transmitiu
                ? Medida("Rede (a internet enviando a live)", rede, s.Rede, "perdidos")
                : new("Rede (a internet enviando a live)", 0, false, true, "não medida: o teste foi só uma gravação"),
        };

        var sug = new List<string>();
        int? mais = qualidadeAtual > 0 ? qualidadeAtual - 1 : null;
        var nomeMenor = mais is { } m ? RegrasEscolhas.Qualidades[m].ToString() : null;

        if (s.Duracao < DuracaoMinima)
        {
            sug.Add($"O teste durou só {(int)s.Duracao.TotalSeconds} segundos. Deixe pelo menos 2 minutos, com o jogo aberto como numa live de verdade.");
            return new(ResultadoTeste.Inconclusivo, "Teste curto demais", s.Duracao, linhas, sug, null);
        }

        if (rend >= LimitePorcento)
            sug.Add("Renderização: o PC não deu conta de desenhar as cenas junto com o jogo. Feche programas abertos, limite o FPS do jogo (por exemplo, a 60) e baixe os gráficos do jogo.");
        if (cod >= LimitePorcento)
            sug.Add(nomeMenor is null
                ? "Codificação: a placa não deu conta mesmo na qualidade mais leve. Feche programas e baixe os gráficos do jogo."
                : $"Codificação: a placa não deu conta desta qualidade. Desça para {nomeMenor} e teste de novo.");
        if (s.Transmitiu && rede >= LimitePorcento)
            sug.Add(nomeMenor is null
                ? "Rede: a internet não deu conta. Use cabo de rede, transmita em menos plataformas e pause downloads e sincronizações."
                : $"Rede: a internet não deu conta. Use cabo de rede ou menos plataformas, ou desça para {nomeMenor} e teste de novo.");

        // o plugin ausente ou uma chave errada não aparecem como perda de quadros: a plataforma simplesmente não recebe nada
        if (s.Transmitiu && s.SaidasAdicionais < plataformasAdicionais)
            sug.Add($"Só {1 + s.SaidasAdicionais} de {1 + plataformasAdicionais} plataformas receberam a live. Confira se o plugin Multiple RTMP está instalado (no OBS, menu Painéis) e se a chave da outra plataforma está certa.");

        if (sug.Count == 0)
        {
            if (!s.Transmitiu) sug.Add("O PC aguentou. A internet só é testada numa transmissão: se puder, repita o teste com Iniciar transmissão (no YouTube, uma live Privada serve).");
            return new(ResultadoTeste.Aprovado, s.Transmitiu ? "Aprovado: a live está pronta!" : "PC aprovado (internet não testada)", s.Duracao, linhas, sug, null);
        }
        // renderização sozinha costuma ser o jogo ou programas abertos; descer a qualidade só quando a codificação ou a rede falham
        var descer = (cod >= LimitePorcento || (s.Transmitiu && rede >= LimitePorcento)) ? mais : null;
        return new(ResultadoTeste.Reprovado, "Ainda não: vale ajustar antes da live", s.Duracao, linhas, sug, descer);
    }
}
