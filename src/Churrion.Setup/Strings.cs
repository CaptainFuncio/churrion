namespace ChurrionSetup;

public static class S
{
    public static string Lang { get; set; } =
        System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es" ? "es" : "en";

    private static readonly Dictionary<string, string> En = new()
    {
        ["Idioma"] = "Language",
        ["Opciones"] = "Options",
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
        ["Comprobando el sistema"] = "Checking your system",
        ["Preparando el paquete"] = "Preparing the package",
        ["Instalando Churrion"] = "Installing Churrion",
        ["Creando accesos directos"] = "Creating shortcuts",
        ["Guardando tus preferencias"] = "Saving your preferences",
        ["Churrion está listo"] = "Churrion is ready",
        ["Versión {0}"] = "Version {0}",
        ["Inicio de la pantalla completa"] = "Full screen experience home",
        ["Churrion se abre al entrar en la experiencia de pantalla completa de Windows"] = "Churrion opens when you enter the Windows full screen experience",
        ["Churrion es la app de inicio de la experiencia de pantalla completa. Puedes cambiarlo en Configuración › Juegos."] =
            "Churrion is the full screen experience home app. You can change this in Settings › Gaming.",
        ["Para usarlo como inicio del modo pantalla completa, ve a Configuración › Juegos › Experiencia de pantalla completa y elige Churrion."] =
            "To use it as the full screen experience home, go to Settings › Gaming › Full screen experience and choose Churrion.",
        ["Cerrar"] = "Close",
        ["Jugar"] = "Play",
        ["No se pudo instalar"] = "Installation failed",
        ["Registro guardado en {0}"] = "Log saved to {0}",
        ["La instalación se canceló."] = "The installation was cancelled.",
        ["La instalación no avanza. Cierra Churrion y la experiencia de pantalla completa si la estás usando, y vuelve a intentarlo."] =
            "The installation is not progressing. Close Churrion and the full screen experience if you are using it, then try again.",
        ["Reintentar"] = "Retry",
        ["Churrion necesita Windows 11 24H2 o posterior."] = "Churrion needs Windows 11 24H2 or later.",
        ["Este instalador no contiene el paquete de Churrion."] =
            "This installer doesn't contain the Churrion package.",
        ["Abriendo Churrion en {0} s…"] = "Opening Churrion in {0} s…",
        ["Jugar ahora"] = "Play now",
        ["Portadas"] = "Cover art",
        ["Opcional. Con una clave gratuita de SteamGridDB, los juegos que no son de Steam tendrán portadas, fondos y logos."] =
            "Optional. With a free SteamGridDB key, games that aren't from Steam get covers, backgrounds and logos.",
        ["1. Escanea el código con el móvil o abre la web aquí."] = "1. Scan the code with your phone or open the website here.",
        ["2. Inicia sesión gratis y pulsa «Generate API Key»."] = "2. Sign in for free and press “Generate API Key”.",
        ["3. Pega la clave aquí. Si la copias en este equipo, se pega sola."] = "3. Paste the key here. If you copy it on this PC, it's pasted automatically.",
        ["Abrir la web aquí"] = "Open the website here",
        ["Saltar"] = "Skip",
        ["Puedes dejarlo vacío y hacerlo luego desde Churrion."] = "You can leave it empty and do it later from Churrion.",
        ["Clave lista ✓"] = "Key ready ✓",
        ["La clave tiene 32 letras y números."] = "The key has 32 letters and numbers.",
        ["Clave detectada en el portapapeles ✓"] = "Key detected from the clipboard ✓",
    };

    public static string T(string es) => Lang == "en" && En.TryGetValue(es, out var en) ? en : es;

    public static string F(string es, params object[] args) => string.Format(T(es), args);
}
