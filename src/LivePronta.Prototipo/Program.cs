// WABEST Live Pronta — protótipo da fase 1: diagnóstico e veredito.
// Só LÊ o computador e mede o upload. Não abre, não altera e não configura o OBS.
//
// Opções:
//   --sem-upload      pula a medição de upload
//   --upload <Mbps>   usa um valor de upload informado em vez de medir (ex.: --upload 30)

using System.Globalization;
using System.Text;
using LivePronta.Core;

Console.OutputEncoding = Encoding.UTF8;
CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pt-BR");

var saida = new StringBuilder();
void Linha(string texto = "")
{
    Console.WriteLine(texto);
    saida.AppendLine(texto);
}

Linha("WABEST Live Pronta — diagnóstico (protótipo 0.1)");
Linha($"Data: {DateTime.Now:dd/MM/yyyy HH:mm}");
Linha("Este programa só lê o computador. Nada no OBS é alterado.");
Linha();

Console.WriteLine("Lendo o computador...");
var sistema = LeitorComputador.LerSistema();
var processador = LeitorComputador.LerProcessador();
var memoria = LeitorComputador.LerMemoriaGB();
var placas = LeitorComputador.LerPlacasVideo();
var obs = LeitorComputador.LerObs();
var rede = LeitorComputador.LerRede();

double? upload = null;
var iUpload = Array.IndexOf(args, "--upload");
if (iUpload >= 0 && iUpload + 1 < args.Length
    && double.TryParse(args[iUpload + 1].Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var informado))
{
    upload = informado;
    Linha($"Upload informado manualmente: {informado:0.0} Mbps");
}
else if (!args.Contains("--sem-upload"))
{
    Console.WriteLine("Medindo o upload por cerca de 12 segundos. Evite usar a internet nesse tempo...");
    try
    {
        upload = await TesteUpload.MedirMbpsAsync(TimeSpan.FromSeconds(12));
    }
    catch (Exception e)
    {
        Linha($"Não foi possível medir o upload ({e.GetType().Name}: {e.Message}).");
        Linha("Rode de novo com --upload <Mbps> usando o valor de um site de teste de velocidade.");
    }
}
Console.WriteLine();

var diagnostico = new Diagnostico(sistema, processador, memoria, placas, obs, rede, upload);
var veredito = CalculadoraVeredito.Calcular(diagnostico);

Linha("== Placas de vídeo encontradas ==");
foreach (var p in placas)
    Linha($"  - {p.Nome} (driver {p.VersaoDriver ?? "?"}): {p.Codificador}");
Linha();

Linha("== Verificação da configuração mínima ==");
foreach (var item in veredito.Itens)
{
    var marca = item.Situacao switch
    {
        Situacao.Ok => "[OK]     ",
        Situacao.Atencao => "[ATENÇÃO]",
        _ => "[FALTA]  ",
    };
    Linha($"{marca} {item.Item}: {item.Encontrado}");
    Linha($"           mínimo: {item.Minimo}");
    if (item.Observacao is not null) Linha($"           {item.Observacao}");
}
Linha();

Linha("== Veredito ==");
Linha(veredito.Resumo);
if (veredito.AtendeMinimo)
    Linha(veredito.PcForte
        ? "PC forte: RTX ou Arc, 6+ núcleos e 16+ GB. Pode receber 1080p 60 qps quando o upload permite."
        : "PC dentro do mínimo, mas não é \"PC forte\" (RTX ou Arc, 6+ núcleos e 16+ GB): a sugestão fica em 30 qps.");
if (veredito.Sugestoes.Count > 0)
{
    Linha();
    Linha("Sugestão por número de plataformas ao mesmo tempo:");
    foreach (var s in veredito.Sugestoes)
        Linha(s.DentroDoRecomendado
            ? $"  {s.Plataformas} plataforma(s): {s.Qualidade} por destino"
            : $"  {s.Plataformas} plataforma(s): acima do recomendado para este upload (risco de travar)");
}
Linha();

var pasta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "WABEST Live Pronta", "Relatorios");
Directory.CreateDirectory(pasta);
var arquivo = Path.Combine(pasta, $"diagnostico-{DateTime.Now:yyyy-MM-dd-HHmm}.txt");
File.WriteAllText(arquivo, saida.ToString(), Encoding.UTF8);
Console.WriteLine($"Relatório salvo em: {arquivo}");

if (!Console.IsInputRedirected)
{
    Console.WriteLine();
    Console.WriteLine("Pressione Enter para fechar.");
    Console.ReadLine();
}
