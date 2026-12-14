# BateriaViper — batería del Razer Viper V4 Pro sin Razer Synapse

Aplicación ligera para Windows 11 que muestra el porcentaje de batería del **Razer Viper V4 Pro** leyendo directamente el receptor USB inalámbrico. No necesita tener Razer Synapse instalado ni abierto.

![Panel de escritorio](docs/panel-escritorio.png)

## Qué hace

- **Panel de escritorio**: anillo de batería con el mouse en el centro, el porcentaje y un rayo cuando está cargando. Se arrastra, cambia de tamaño con la rueda del mouse o la esquina, y su fondo se ajusta con una barra (de negro sólido a sin fondo).
- **Número de juego**: un iconito de batería + el porcentaje, siempre encima y atravesable por los clics. Se muestra u oculta con **Ctrl + Alt + B**, también dentro del juego.
- **Ícono en la bandeja** con el número de batería.
- Lee cada 30 segundos y apenas conectas el receptor. Muestra `--%` si no hay lectura.
- Filtra lecturas falsas del receptor (el 0 % que manda cuando el mouse se duerme, saltos imposibles).
- Inicia con Windows sin pedir permisos de administrador.
- Pesa unos 50 KB y no usa librerías externas.

![Número de juego](docs/numero-juego.png)

![Fondos del panel](docs/fondos-panel.png)

## Instalación

1. Descarga [`descargar/BateriaViper.exe`](descargar/BateriaViper.exe).
2. Guárdalo en una carpeta fija y dale doble clic.
   Si Windows muestra "Windows protegió su PC": **Más información → Ejecutar de todas formas** (sale porque el `.exe` no está firmado).
3. Listo: queda configurado para iniciar con Windows. Clic derecho en el ícono de la bandeja para ver las opciones.

Requisitos: Windows 10/11 con .NET Framework 4.8 (ya viene incluido en Windows 11).

## Widget de Game Bar (pantalla completa) sin Visual Studio

Probado en un segundo PC (ASUS ROG Strix G17, Windows 11) sin Visual Studio.

1. Descarga [`descargar/BateriaMouse_Widget_1.8_Instalador.zip`](descargar/BateriaMouse_Widget_1.8_Instalador.zip) y descomprímelo.
2. **Instala el certificado** (una sola vez): doble clic en `BateriaMouse_1.8.0.0_x64.cer` → **Instalar certificado** → **Equipo local** → "Colocar todos los certificados en el siguiente almacén" → **Entidades de certificación raíz de confianza** → Finalizar → **Sí** al aviso de seguridad.
3. Doble clic en `BateriaMouse_1.8.0.0_x64.msix` → **Install**.
   - Si dice que falta un componente, instala antes los tres archivos de `Dependencies\x64`.
   - Alternativa: clic derecho en `Install.ps1` → **Ejecutar con PowerShell** (hace los pasos 2 y 3 solo).
4. Abre **BateriaViper.exe** (es el que le pasa la batería al widget).
5. **Win + G** → **menú de Widgets** → busca **Bateria Mouse** y márcalo con la **estrella ⭐** (favorito).
6. Aparece el **ícono de batería del mouse** en la barra de la Game Bar: dale clic para abrir el widget.
7. Acomódalo donde quieras y ánclalo con el pin 📌.

### Problemas comunes
| Problema | Solución |
|---|---|
| "The app package's publisher certificate could not be verified" | Falta el paso 2, o el certificado se instaló en "Usuario actual". Repítelo eligiendo **Equipo local** y **raíz de confianza**. |
| El widget no aparece en la barra de la Game Bar | En el **menú de Widgets** márcalo con la **estrella ⭐**. Si ni siquiera sale en el menú, reinicia la Game Bar (Configuración → Aplicaciones → Xbox Game Bar → Opciones avanzadas → Finalizar) o el PC. |
| El widget muestra `--%` | BateriaViper no está abierto o el receptor no está conectado a ese PC. |
| La barra del pin queda fuera de la pantalla | La dibuja la Game Bar siempre encima del widget: ánclalo un poco más abajo del borde y luego súbelo. |

## Cómo funciona

El receptor del Viper V4 Pro (VID `1532`, PID `00E6`; con cable `00E5`) acepta los reportes HID de 90 bytes del protocolo de Razer documentado por el proyecto OpenRazer:

| Consulta | Clase | Comando | Respuesta |
|---|---|---|---|
| Nivel de batería | `0x07` | `0x80` | byte 9: valor de 0 a 255 |
| ¿Está cargando? | `0x07` | `0x84` | byte 9: 0 o 1 |

El porcentaje se calcula así:

$$\text{porcentaje} = \frac{\text{valor crudo}}{255} \times 100$$

Por ejemplo, si el mouse responde 189: 189 ÷ 255 × 100 = 74,1 → **74 %**.

La comunicación usa solo funciones de Windows (`hid.dll` y `setupapi.dll`) mediante P/Invoke.

## Valorant y Vanguard

- El programa no inyecta nada en el juego, no lee su memoria ni instala controladores: son ventanas normales de Windows.
- El atajo de teclado usa `RegisterHotKey`, la función estándar de Windows para atajos globales; no lee el teclado.
- **Limitación:** una ventana flotante no se ve en "pantalla completa" exclusiva. Para ese caso está el widget de Xbox Game Bar (`widget-gamebar/`), que recibe el porcentaje desde BateriaViper. Probado en Valorant en pantalla completa (pasos en [Widget de Game Bar](#widget-de-game-bar-pantalla-completa-sin-visual-studio)).
- No hay una confirmación oficial de Riot sobre esta aplicación en particular.

## Prueba de que el porcentaje es real

Clic derecho en el ícono → **Prueba de lectura (detalle)**: muestra el valor crudo que manda el mouse y la cuenta. Luego cierra BateriaViper, abre [Razer Synapse Web](https://synapse.razer.com) y compara (puede variar 1 % por redondeo). No los tengas abiertos a la vez.

## Estructura del repositorio

```
src/BateriaViper/      Aplicación principal en C# (.NET Framework 4.8)
  Hid.cs               Acceso a USB HID con las funciones de Windows
  Lector.cs            Protocolo de Razer: batería y carga
  Panel.cs             Dibujo del panel de escritorio
  Overlay.cs           Ventanas transparentes por píxel (UpdateLayeredWindow)
  Config.cs            config.ini, inicio con Windows y registro
  Program.cs           Lógica principal, filtro de lecturas, menú y atajo
widget-gamebar/        Widget de Xbox Game Bar (UWP) para pantalla completa
version-python/        Primera versión (Python + hidapi), como historial
descargar/             El .exe compilado
docs/                  Imágenes
```

## Compilar

Abre `src/BateriaViper/BateriaViper.csproj` en Visual Studio y compila en **Release**.

## Autor

Brayan Esteban Solano Holguin ([@Besh0203](https://github.com/Besh0203)) — Ingeniería, Universidad Libre seccional Cali.

## Aviso

- Proyecto independiente y sin ánimo de lucro. **No está afiliado, asociado ni respaldado por Razer Inc.** "Razer", "Viper" y "Synapse" son marcas de sus respectivos dueños y se mencionan solo para indicar compatibilidad.
- El protocolo de batería fue documentado por el proyecto [OpenRazer](https://github.com/openrazer/openrazer); el código de este repositorio es propio.
- Se usa bajo tu propia responsabilidad. No hay confirmación oficial de Riot Games sobre el uso con Vanguard.

## Licencia

MIT. Ver [LICENSE](LICENSE).
