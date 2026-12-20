# MineLaunch

Launcher de Minecraft Java (Visual Studio, C# WinForms, .NET 8).

Abre `MineLaunch.sln` con Visual Studio 2022 (carga *Desarrollo de escritorio con .NET*) y pulsa F5.

## Perfiles y carpeta de guardado
Cada perfil tiene su **carpeta del juego** (`--gameDir`): mundos, mods, resource packs, capturas, config.
Origen del juego: versión oficial de Mojang (se descarga sola) o tu propio `.jar`
(si se llama como una versión oficial, p. ej. `15w14a.jar`, usa las librerías de Mojang; si hay un `.json`
al lado, se usa como versión completa).

## Mods y recursos (botón «Mods y recursos…»)
Explorador de **Modrinth** (sin cuenta ni clave). Filtra por versión de Minecraft y loader.
- **Mods** → `mods/` (instala también las dependencias obligatorias, p. ej. Fabric API)
- **Packs de recursos** → `resourcepacks/`
- **Shaders** → `shaderpacks/` (necesitan Iris u OptiFine)
- **Data packs** → `saves/<mundo>/datapacks/` (eliges el mundo)
- **Modpacks (.mrpack)** → crea un **perfil nuevo** con su propia carpeta (solo Fabric/Quilt)

Para usar mods: en *Editar perfil* pulsa **Instalar Fabric** (o Quilt) con la versión de Minecraft elegida.
Forge/NeoForge no se instalan automáticamente.

## Mapas (botón «Importar mapa…»)
Modrinth no aloja mapas, así que se importan: desde un `.zip`, desde una carpeta o desde un enlace
directo a un `.zip`. Se copian a `saves/` de la carpeta del perfil.

## Datos
Ajustes y perfiles: `%AppData%\.minelaunch` (si existía `.mclauncher` de la versión anterior, se migra solo).
Descargas compartidas (versiones, librerías, recursos): `%AppData%\.minelaunch\data`.

## Limitaciones
Cuenta offline (sin login de Microsoft). Sin instalador automático de Forge/NeoForge.
