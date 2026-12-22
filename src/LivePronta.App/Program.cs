// WABEST Live Pronta — aplicativo.
// Opção para testes seguros: --pasta-obs <pasta>  escreve o perfil numa pasta escolhida em vez do OBS de verdade.
using LivePronta.App;

ApplicationConfiguration.Initialize();
var i = Array.IndexOf(args, "--pasta-obs");
var pastaObs = i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
Application.Run(new JanelaPrincipal(pastaObs));
