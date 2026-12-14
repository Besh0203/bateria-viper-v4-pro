# Historial de versiones

## 1.8
- Instalador del widget de Game Bar (`descargar/BateriaMouse_Widget_1.8_Instalador.zip`): se instala con `Install.ps1`, sin Visual Studio. Paquete firmado (CN=besh), versión 1.8.0.0.
- "Batería a color" ahora es un submenú: se elige por separado para el número de juego (overlay), el panel de escritorio y el widget de Game Bar. También hay "Todas a color" y "Todas blancas".
- Si venías de la 1.7, las tres opciones arrancan con lo que tenías elegido.
- Corregido: los comentarios del config.ini ("; ...") hacían que algunas opciones (batería a color, intervalo) no se leyeran bien al reiniciar.

## 1.7 (+ widget 2.2)
- Nueva opción en el menú: "Batería a color" (verde/amarillo/rojo según nivel) o siempre blanca. Aplica al número de juego, al panel y al widget de Game Bar.
- El número siempre en blanco; el color va solo en la batería.

## Widget de Game Bar 2.1
- Estilo discreto parecido al overlay de NVIDIA: letra delgada y sombra suave. La batería sigue en verde, amarillo bajo 50 % y rojo bajo 20 %.

## Widget de Game Bar 2.0
- Mismo diseño que el número de juego: iconito de batería que se llena (verde, amarillo, rojo), porcentaje con contorno y rayo al cargar.
- Sin fondo y pequeño (110 × 32); se escala al cambiar el tamaño del widget.
- Probado en Valorant en pantalla completa.

## 1.6
- Tamaño libre del panel: rueda del mouse o arrastrar la esquina (50 % a 300 %).
- Barras deslizables en el menú para el fondo (opacidad) y el tamaño del panel.

## 1.5
- Opciones de tamaño y fondo del panel.

## 1.4
- Iconito de batería a la izquierda del número de juego, con relleno verde, amarillo o rojo.

## 1.3
- Panel de escritorio y número de juego funcionando a la vez.
- Atajo global Ctrl + Alt + B para mostrar u ocultar el número de juego.

## 1.2
- Nuevo panel de escritorio con anillo de batería, mouse y rayo al cargar.

## 1.1
- Número de batería en el ícono de la bandeja.
- Rayo amarillo al cargar en lugar del signo +.

## 1.0 — de Python a C#
- Reescrita en C# (.NET Framework 4.8): un solo `.exe` de ~45 KB, sin instalar Python.
- Menos RAM que la versión en Python + tkinter.
- Filtro de lecturas falsas, mantiene el último valor si el mouse se duerme, lee al conectar el receptor.
- Inicio con Windows, configuración guardada, prueba de lectura con el valor crudo.

## 0.1 — versión en Python
- Script con `hidapi` y `tkinter` (carpeta `version-python/`).
- Primera lectura exitosa de la batería directamente del receptor.
