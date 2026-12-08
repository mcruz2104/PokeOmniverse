# PokeOmniverse

Aplicación de escritorio para Windows que junta en un solo sitio todo lo necesario para preparar una partida
de Pokémon: explorar la ROM, randomizarla, editarla y retocar la partida guardada.
Interfaz en español e inglés, con estética pixel, temas de color personalizables, varias fuentes pixeladas y tamaño de letra ajustable. Se adapta a ventanas pequeñas.

## Qué hace

- **Centro de control:** busca tus ROMs en las carpetas habituales, detecta el juego y lo carga con un clic.
- **Explorador de rutas:** encuentros salvajes, entrenadores, estáticos, tiendas y objetos de cada zona, leídos de la propia ROM.
- **Explorador de Pokémon:** la Pokédex de esa ROM (estadísticas, habilidades, evoluciones y movimientos), también después de randomizarla.
- **Wikidex universal:** los 1.025 Pokémon (Gen 1–9) sin conexión, con tabla de debilidades y estadísticas como en WikiDex.
- **Randomizer:** todas las opciones de Universal Pokémon Randomizer ZX, presets listos (Nuzlocke, Dualocke, caos total...)
  y extras propios como el escalado de nivel inteligente. Genera un registro de cambios y guías para Nuzlocke y evoluciones.
- **Editor de partidas (PKHeX.Core):** cajas, equipo e inventario. Siempre crea una copia `.bak` antes de guardar.

## Juegos compatibles

| Consola | Juegos | Randomizer | Editar ROM |
|---|---|---|---|
| NDS | Diamante/Perla, Platino, HGSS, Negro/Blanco, Negro 2/Blanco 2 | ✅ | ✅ |
| 3DS | X/Y, Rubí Omega/Zafiro Alfa, Sol/Luna, Ultrasol/Ultraluna | ✅ | ✅ |
| Switch | Espada/Escudo (como mod LayeredFS) | ✅ | — |
| GB/GBC/GBA | Gen 1–3 | ✅ (sin probar a fondo) | — |

Las ROMs no se incluyen: usa copias de tus propios juegos.

## Requisitos

- Windows 10/11 y el [SDK de .NET 10](https://dotnet.microsoft.com/download) para compilar.
- Java 8 o superior.
- En la carpeta `tools/`:
  - `PokeRandoZX.jar` (Universal Pokémon Randomizer ZX) **versión 4.6.1**, la versión con la que funcionan los puentes.
  - `ndstool`, `3dstool`, `ctrtool` y `makerom` para abrir y volver a montar ROMs de NDS y 3DS.
- Solo para Switch: [pkNX](https://github.com/kwsch/pkNX) compilado, tus `prod.keys` y, en Espada/Escudo,
  la actualización 1.3.2 junto a la NSP del juego.

## Compilar y ejecutar

```powershell
# Ejecutar en modo desarrollo
dotnet run --project src/PokeOmniverse.App

# Generar PokeOmniverse.exe (un solo archivo, más la carpeta switchbridge)
dotnet publish src/PokeOmniverse.App -c Release

# Compilar los puentes Java (desde tools/)
javac --release 8 -cp PokeRandoZX.jar PokeOmniInspector.java PokeOmniItemLocator.java PokeOmniRomEditor.java PokeOmniTradePatcher.java PokeOmniRandomizerBridge.java
```

Deja `PokeOmniverse.exe`, la carpeta `switchbridge` y la carpeta `tools` juntos y ábrelo.

## Cómo está hecho

```
src/
├── PokeOmniverse.App/           Interfaz WPF
├── PokeOmniverse.Core/          Lógica: detección de ROMs, análisis, randomizer, editores, partidas
└── PokeOmniverse.SwitchBridge/  Proceso aparte para Switch (extrae la NSP y randomiza con pkNX)
tools/                           Puentes Java que hablan con PokeRandoZX
```

- **NDS, 3DS y GB:** la app lanza los puentes Java, que usan PokeRandoZX para leer, randomizar y parchear la ROM.
- **Switch:** `PokeOmniSwitchBridge` corre en su propio proceso, porque pkNX usa otra versión de PKHeX.Core que la app.
  El resultado se deja como mod de Ryujinx en `mods/contents/<TitleID>/PokeOmniverse_Mod`.
- **Partidas:** se leen y escriben con PKHeX.Core.

La configuración (carpetas de ROMs, ruta de Java, idioma y aspecto) se guarda sola en `%APPDATA%\PokeOmniverse\settings.json`.

## Créditos

- [Universal Pokémon Randomizer ZX](https://github.com/Ajarmar/universal-pokemon-randomizer-zx)
- [PKHeX](https://github.com/kwsch/PKHeX) y [pkNX](https://github.com/kwsch/pkNX)
- [LibHac](https://github.com/Thealexbarney/LibHac)
- Iconos de Pokémon y tipos de [Pokémon Showdown](https://pokemonshowdown.com/) y [PokéSprite](https://github.com/msikma/pokesprite)
- Fuente Pixel Operator de Jayvee Enaguas (CC0)
- Fuentes Press Start 2P, VT323, Pixelify Sans y Silkscreen (SIL Open Font License 1.1; las licencias están en `src/PokeOmniverse.App/Assets/Fonts`)

## Licencia

GPL-3.0 (ver `LICENSE`), la misma que PKHeX, pkNX y Universal Pokémon Randomizer ZX.

Proyecto de fans sin ánimo de lucro. Pokémon y sus nombres son marcas de Nintendo, Game Freak y The Pokémon Company.
