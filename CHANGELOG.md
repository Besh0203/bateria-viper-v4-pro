# Historial de versiones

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
