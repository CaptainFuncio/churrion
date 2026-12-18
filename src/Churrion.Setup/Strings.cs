namespace ChurrionSetup;

public static class S
{
    public static string Lang { get; set; } =
        System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es" ? "es" : "en";

    private static readonly Dictionary<string, string> En = new()
    {
        ["Idioma"] = "Language",
        ["Opciones"] = "Options",
        ["Personalizar"] = "Customize",
        ["Instalar"] = "Install",
        ["Te damos la bienvenida"] = "Welcome",
        ["Churrion reúne tus juegos de Steam, Epic, GOG y más en una interfaz de consola para tu portátil."] =
            "Churrion brings your Steam, Epic, GOG and other games together in a console-style interface for your handheld.",
        ["IDIOMA"] = "LANGUAGE",
        ["Salir"] = "Exit",
        ["Continuar"] = "Continue",
        ["Atrás"] = "Back",
        ["Opciones de instalación"] = "Install options",
        ["Puedes cambiarlas después en Ajustes."] = "You can change these later in Settings.",
        ["Abrir al iniciar Windows"] = "Open when Windows starts",
        ["Arranca directamente en Churrion, como una consola"] = "Boots straight into Churrion, like a console",
        ["Acceso directo en el escritorio"] = "Desktop shortcut",
        ["También aparece siempre en el menú Inicio"] = "It always appears in the Start menu too",
        ["Abrir Churrion al terminar"] = "Open Churrion when finished",
        ["Se instala para tu usuario. Puedes desinstalarlo desde Configuración › Aplicaciones."] =
            "Installed for your user. You can uninstall it from Settings › Apps.",
        ["Hazlo tuyo"] = "Make it yours",
        ["Todo esto y mucho más se cambia luego en Personalizar."] = "You can change all this and much more later in Customize.",
        ["TEMA"] = "THEME",
        ["COLOR DE ACENTO"] = "ACCENT COLOR",
        ["MODO"] = "MODE",
        ["DISEÑO DE INICIO"] = "HOME LAYOUT",
        ["Oscuro"] = "Dark",
        ["Claro"] = "Light",
        ["Vista previa"] = "Preview",
        ["Inicio"] = "Home",
        ["Biblioteca"] = "Library",
        ["Buscar"] = "Search",
        ["Tu juego"] = "Your game",
        ["Jugado hace 2 días"] = "Played 2 days ago",
        ["Del tema"] = "Theme",
        ["Comprobando el sistema"] = "Checking your system",
        ["Preparando el paquete"] = "Preparing the package",
        ["Instalando Churrion"] = "Installing Churrion",
        ["Creando accesos directos"] = "Creating shortcuts",
        ["Aplicando tu personalización"] = "Applying your customization",
        ["Churrion está listo"] = "Churrion is ready",
        ["Versión {0}"] = "Version {0}",
        ["Para usarlo como inicio del modo pantalla completa, ve a Configuración › Juegos › Experiencia de pantalla completa y elige Churrion."] =
            "To use it as the full screen experience home, go to Settings › Gaming › Full screen experience and choose Churrion.",
        ["Cerrar"] = "Close",
        ["Jugar"] = "Play",
        ["Abriendo Churrion…"] = "Opening Churrion…",
        ["No se pudo instalar"] = "Installation failed",
        ["Registro guardado en {0}"] = "Log saved to {0}",
        ["La instalación se canceló."] = "The installation was cancelled.",
        ["La instalación no avanza. Cierra Churrion y la experiencia de pantalla completa si la estás usando, y vuelve a intentarlo."] =
            "The installation is not progressing. Close Churrion and the full screen experience if you are using it, then try again.",
        ["Reintentar"] = "Retry",
        ["Churrion necesita Windows 11 24H2 o posterior."] = "Churrion needs Windows 11 24H2 or later.",
        ["Este instalador no contiene el paquete de Churrion."] =
            "This installer doesn't contain the Churrion package.",
        ["Elegir"] = "Choose",
        ["Mover"] = "Move",
        ["Medianoche"] = "Midnight",
        ["Brasa"] = "Ember",
        ["Clásico"] = "Classic",
        ["Compacto"] = "Compact",
        ["Grande"] = "Large",
        ["Panorámico"] = "Widescreen",
        ["Instalando…"] = "Installing…",
        ["Abriendo Churrion en {0} s…"] = "Opening Churrion in {0} s…",
        ["Jugar ahora"] = "Play now",
        ["No se pudo abrir Churrion"] = "Couldn't open Churrion"
    };

    public static string T(string es) => Lang == "en" && En.TryGetValue(es, out var en) ? en : es;

    public static string F(string es, params object[] args) => string.Format(T(es), args);
}
