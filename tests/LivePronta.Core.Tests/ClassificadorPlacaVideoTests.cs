using LivePronta.Core;

namespace LivePronta.Core.Tests;

public class ClassificadorPlacaVideoTests
{
    [Theory]
    [InlineData("NVIDIA GeForce RTX 3050 Laptop GPU", Fabricante.Nvidia, NivelCodificador.Forte)]
    [InlineData("NVIDIA GeForce GTX 1650", Fabricante.Nvidia, NivelCodificador.Minimo)]
    [InlineData("NVIDIA GeForce GTX 1660Ti", Fabricante.Nvidia, NivelCodificador.Minimo)]
    [InlineData("NVIDIA GeForce GTX 1060 6GB", Fabricante.Nvidia, NivelCodificador.AbaixoDoMinimo)]
    [InlineData("NVIDIA GeForce MX450", Fabricante.Nvidia, NivelCodificador.Nenhum)]
    [InlineData("Intel(R) Arc(TM) A770 Graphics", Fabricante.Intel, NivelCodificador.Forte)]
    [InlineData("Intel(R) Iris(R) Xe Graphics", Fabricante.Intel, NivelCodificador.Minimo)]
    [InlineData("Intel(R) UHD Graphics 620", Fabricante.Intel, NivelCodificador.Minimo)]
    [InlineData("Intel(R) HD Graphics 630", Fabricante.Intel, NivelCodificador.Minimo)]
    [InlineData("Intel(R) HD Graphics 520", Fabricante.Intel, NivelCodificador.AbaixoDoMinimo)]
    [InlineData("AMD Radeon RX 580", Fabricante.Amd, NivelCodificador.Minimo)]
    [InlineData("AMD Radeon RX 6600M", Fabricante.Amd, NivelCodificador.Minimo)]
    [InlineData("AMD Radeon(TM) Graphics", Fabricante.Amd, NivelCodificador.Minimo)]
    [InlineData("AMD Radeon 780M", Fabricante.Amd, NivelCodificador.Minimo)]
    [InlineData("AMD Radeon R7 200 Series", Fabricante.Amd, NivelCodificador.AbaixoDoMinimo)]
    [InlineData("Microsoft Basic Display Adapter", Fabricante.Desconhecido, NivelCodificador.Nenhum)]
    [InlineData("Parsec Virtual Display Adapter", Fabricante.Desconhecido, NivelCodificador.Nenhum)]
    public void Classifica_pelo_nome(string nome, Fabricante fabricante, NivelCodificador nivel)
    {
        var placa = ClassificadorPlacaVideo.Classificar(nome);
        Assert.Equal(fabricante, placa.Fabricante);
        Assert.Equal(nivel, placa.Nivel);
    }
}
