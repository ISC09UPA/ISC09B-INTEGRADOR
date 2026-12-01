namespace InvernaderoInteligente.Domain.Entities;

public class ConfiguracionRiego
{
    public int id_Configuracion { get; set; } // fila única (id = 1)
    public bool automatico { get; set; }
    public double umbral { get; set; }
    public double umbralMin { get; set; } = 25;
    public double umbralMax { get; set; } = 75;
    public string bombaEstado { get; set; } = "ready"; // ready | regando | desconectada
    public int segundosRestantes { get; set; }
    public bool focoEncendido { get; set; } // luz (lámpara)
    public bool ventanasAbiertas { get; set; } // ventanas (servos)
}
