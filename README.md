<img width="1200" height="1200" alt="minecraft-logo--v1" src="https://github.com/user-attachments/assets/ebbd2947-df27-4c66-9505-5647199ef746" />

# MineLaunch 1.3

Launcher de Minecraft Java (Visual Studio 2022, C# WinForms, .NET 8) con letra y colores estilo Minecraft.


## Qué incluye
- **Perfiles** con su propia carpeta de guardado (`--gameDir`): mundos, mods, config, capturas.
- **Mods y recursos** (Modrinth): mods con dependencias, packs de recursos, shaders, data packs y modpacks (.mrpack) que crean un perfil nuevo.
- **Fabric / Quilt / Forge / NeoForge**: botones "Instalar ..." en *Editar perfil* (elige antes la versión de Minecraft).
  Fabric y Quilt crean su JSON al instante. Forge y NeoForge descargan el instalador oficial y lo ejecutan solos
  (`--installClient` sobre la carpeta de datos del launcher) mostrando el progreso; tarda unos minutos y necesita
  el Java que pide esa versión (Java 17 para 1.18-1.20.4, 21 para 1.20.5+). Los modpacks .mrpack de Forge/NeoForge también se instalan.
- **Importar mapa**: desde .zip, carpeta o enlace directo a .zip.
- **Servidores** (antes McServerLauncher): varios servidores guardados, descarga del jar (Vanilla de Mojang o Paper),
  Java automático según el jar, RAM mín/máx, EULA, consola con colores e historial de comandos (flechas arriba/abajo),
  editor de `server.properties`, parada segura (`stop` y, si no cierra en 30 s, forzado) y tiempo en marcha.
- **Versiones** (antes McJsonGenerator):
  - *Catálogo de versiones*: descarga el .json (y el .jar) de las versiones que marques, con comprobación SHA1,
    descarga en paralelo, "saltar lo que ya existe" y cancelar. Se guardan en la carpeta de versiones del launcher.
  - *Crear versión desde un .jar*: para Alpha/Beta que no están en Mojang; genera el .json (LaunchWrapper + LWJGL 2)
    con Java 8, copia el .jar y crea el perfil.
- Los perfiles de la versión anterior (`.mclauncher`) se migran solos a `.minelaunch`.

## Fuente
`Assets/minecraft.ttf`: "Minecraft Regular" de Pwnage_Block (CC BY-SA 3.0), modificada para añadir tildes, ñ, diéresis y ç.
Ver `Assets/FONT-LICENSE.txt`. Si falta el archivo, el launcher usa Segoe UI.
## Límites

Proyecto personal de código abierto en desarrollo. NeoForge solo para 1.20.2 en adelante (el de 1.20.1 usa otro nombre en Maven).


## Fuentes de mods y recursos (v1.4.0)

En "Mods y recursos..." hay un selector de fuente:

- **Modrinth**: mods, modpacks, packs de recursos, shaders, data packs y plugins. Sin clave.
- **CurseForge**: mods, packs de recursos, shaders, data packs y plugins. Necesita una clave API gratuita
  (console.curseforge.com); se pega con el boton "Clave CurseForge..." y se guarda en la configuracion.
  Algunos autores bloquean las descargas fuera de la web: en ese caso el launcher te da el enlace.
- **Hangar**: plugins de Paper (sin clave).
- **GitHub (releases)**: repos con el tema minecraft-mod o minecraft-plugin; descarga el .jar de la ultima release.
  La columna muestra estrellas en vez de descargas.

Los plugins se instalan en la carpeta `plugins` del servidor que elijas (Servidores...).
