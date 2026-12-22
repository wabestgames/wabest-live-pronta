// WABEST Live Pronta — aplicativo.
// Opções para testes seguros:
//   --pasta-obs <pasta>      escreve o perfil e as cenas numa pasta escolhida em vez do OBS de verdade
//   --sem-audio-do-windows   não muda o som/microfone padrão nem os ajustes dos aparelhos
//                            (esses ajustes valem para o PC inteiro, em todas as contas do Windows)
using LivePronta.App;

ApplicationConfiguration.Initialize();
var i = Array.IndexOf(args, "--pasta-obs");
var pastaObs = i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
Application.Run(new JanelaPrincipal(pastaObs, args.Contains("--sem-audio-do-windows")));
