namespace Grab.Config;

public class GrabConfig
{
    /// <summary>
    /// Arma que actua como pistola gravitatoria. Con ella en la mano, manten Mouse2 para agarrar.
    /// </summary>
    public string ArmaGrab { get; set; } = "weapon_taser";

    /// <summary>
    /// Distancia maxima (unidades) a la que se puede agarrar un objetivo.
    /// </summary>
    public float DistanciaMaxima { get; set; } = 1500.0f;

    /// <summary>
    /// Distancia minima (unidades) a la que se puede acercar el objetivo.
    /// </summary>
    public float DistanciaMinima { get; set; } = 80.0f;

    /// <summary>
    /// Unidades por tick que se acerca/aleja el objetivo manteniendo E (acercar) o R (alejar).
    /// </summary>
    public float VelocidadAjuste { get; set; } = 8.0f;

    /// <summary>
    /// Unidades por pulsacion de los comandos sueltos acercar / alejar.
    /// </summary>
    public float PasoAjuste { get; set; } = 50.0f;

    /// <summary>
    /// Bajada vertical (unidades) respecto a la mira al sostener jugadores, para centrarlos en pantalla.
    /// </summary>
    public float OffsetVertical { get; set; } = 35.0f;

    /// <summary>
    /// Radio (unidades) alrededor de la linea de mira para detectar objetos pequenos (armas en el suelo).
    /// </summary>
    public float RadioBusqueda { get; set; } = 60.0f;

    /// <summary>
    /// Permitir agarrar jugadores.
    /// </summary>
    public bool AgarrarJugadores { get; set; } = true;

    /// <summary>
    /// Permitir agarrar objetos fisicos.
    /// </summary>
    public bool AgarrarObjetos { get; set; } = true;

    /// <summary>
    /// Prefijos de nombre de entidad que cuentan como objeto agarrable.
    /// </summary>
    public List<string> PrefijosObjetos { get; set; } = ["prop_physics", "prop_ragdoll", "weapon_", "item_", "chicken"];

    /// <summary>
    /// Permiso necesario para usar el grab. Vacio = todos pueden usarlo.
    /// </summary>
    public string Permiso { get; set; } = "";

    /// <summary>
    /// Prefijo de los mensajes de chat.
    /// </summary>
    public string Prefijo { get; set; } = "[Grab]";
}
