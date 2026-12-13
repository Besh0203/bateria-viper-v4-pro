"""
Overlay de batería para mouse Razer (pensado para Viper V4 Pro).

- Ventana aparte, siempre encima, transparente a los clics. No toca el juego
  (no inyecta nada ni lee memoria), así que no interfiere con Vanguard.
- En Valorant usa modo "Ventana completa" para que se vea.

Atajos:
  Ctrl+Alt+B  -> mostrar / ocultar
  Ctrl+Alt+M  -> mover a otra esquina
  Ctrl+Alt+Q  -> cerrar

Uso:
  pip install hidapi
  python overlay_bateria.py          (overlay)
  python overlay_bateria.py --test   (diagnóstico en consola)
"""
import argparse
import ctypes
import logging
import os
import queue
import sys
import threading
import time
from ctypes import wintypes
from logging.handlers import RotatingFileHandler

try:
    import hid
except ImportError:
    print("Falta la librería hidapi. Instálala con:  pip install hidapi")
    sys.exit(1)

# ----------------- Configuración -----------------
RAZER_VID = 0x1532
INTERVALO_SEG = 30          # cada cuánto se lee la batería
ESQUINA_INICIAL = 1         # 0=arriba-izq 1=arriba-der 2=abajo-der 3=abajo-izq
MARGEN_PX = 12
OPACIDAD = 0.80
FUENTE = ("Segoe UI", 11, "bold")
TRANSACTION_IDS = (0x1F, 0x3F, 0xFF)   # se prueban en orden
# Nombre de familia del paquete del widget de Game Bar (Visual Studio ->
# Package.appxmanifest -> Empaquetado -> "Nombre de familia de paquete").
# Déjalo vacío si no usas el widget.
PACKAGE_FAMILY = "BateriaMouse_c7ybykqv90hvj"

DIR = os.path.dirname(os.path.abspath(__file__))
log = logging.getLogger("overlay")
log.setLevel(logging.INFO)
_h = RotatingFileHandler(os.path.join(DIR, "overlay_bateria.log"),
                         maxBytes=200_000, backupCount=1, encoding="utf-8")
_h.setFormatter(logging.Formatter("%(asctime)s %(levelname)s %(message)s"))
log.addHandler(_h)


# ----------------- Protocolo Razer (documentado por OpenRazer) -----------------
def _reporte(tid, clase, cmd, tam):
    r = bytearray(90)
    r[1] = tid
    r[5] = tam
    r[6] = clase
    r[7] = cmd
    crc = 0
    for b in r[2:88]:
        crc ^= b
    r[88] = crc
    return bytes(r)


def _consultar(dev, tid, clase, cmd):
    """Devuelve los 90 bytes de respuesta o None."""
    for _ in range(3):  # reintentos si el dispositivo está ocupado (ej. Synapse)
        dev.send_feature_report(b"\x00" + _reporte(tid, clase, cmd, 0x02))
        time.sleep(0.07)
        resp = bytes(dev.get_feature_report(0, 91))
        if len(resp) == 91:
            resp = resp[1:]
        if len(resp) < 90:
            return None
        estado = resp[0]
        if estado == 0x01:          # ocupado
            time.sleep(0.1)
            continue
        if estado == 0x02 and resp[6] == clase and resp[7] == cmd:
            return resp
        return None
    return None


class LectorBateria:
    def __init__(self):
        self.path = None
        self.tid = None

    def _probar(self, path, tids):
        dev = hid.device()
        try:
            dev.open_path(path)
            for tid in tids:
                r = _consultar(dev, tid, 0x07, 0x80)
                if r is not None:
                    carga = _consultar(dev, tid, 0x07, 0x84)
                    pct = round(r[9] / 255 * 100)
                    cargando = bool(carga and carga[9])
                    return tid, pct, cargando
        except Exception as e:
            log.debug("fallo %s: %s", path, e)
        finally:
            try:
                dev.close()
            except Exception:
                pass
        return None

    def leer(self):
        """(porcentaje, cargando) o None si no se pudo."""
        if self.path:
            res = self._probar(self.path, (self.tid,))
            if res:
                return res[1], res[2]
            log.info("Se perdió la conexión, buscando de nuevo")
            self.path = self.tid = None

        vistos = set()
        for d in hid.enumerate(RAZER_VID):
            p = d["path"]
            if p in vistos:
                continue
            vistos.add(p)
            res = self._probar(p, TRANSACTION_IDS)
            if res:
                self.path, self.tid = p, res[0]
                log.info("Dispositivo encontrado PID=%04X interfaz=%s tid=%02X",
                         d["product_id"], d.get("interface_number"), res[0])
                return res[1], res[2]
        return None


def escribir_para_widget(dato):
    """Deja el dato en la carpeta del widget: 'porcentaje;cargando;hora'."""
    if not PACKAGE_FAMILY or not dato:
        return
    carpeta = os.path.join(os.environ.get("LOCALAPPDATA", ""), "Packages",
                           PACKAGE_FAMILY, "LocalState")
    if not os.path.isdir(carpeta):
        log.warning("No existe la carpeta del widget: %s", carpeta)
        return
    final = os.path.join(carpeta, "bateria.txt")
    tmp = final + ".tmp"
    with open(tmp, "w", encoding="utf-8") as f:
        f.write(f"{dato[0]};{int(dato[1])};{int(time.time())}")
    os.replace(tmp, final)  # escritura atómica: el widget nunca lee a medias


def modo_solo_widget():
    """Sin ventana: solo alimenta el widget de Game Bar."""
    lector = LectorBateria()
    log.info("Modo solo widget iniciado")
    while True:
        try:
            escribir_para_widget(lector.leer())
        except Exception as e:
            log.exception("Error: %s", e)
        time.sleep(INTERVALO_SEG)


def modo_test():
    print("Dispositivos Razer encontrados:")
    lista = hid.enumerate(RAZER_VID)
    if not lista:
        print("  Ninguno. ¿Está conectado el receptor?")
    for d in lista:
        print(f"  PID={d['product_id']:04X}  interfaz={d.get('interface_number')}  "
              f"{d.get('product_string')}")
    res = LectorBateria().leer()
    print("\nResultado:", f"{res[0]}%  cargando={res[1]}" if res else
          "no se pudo leer la batería")


# ----------------- Windows: instancia única y atajos -----------------
user32 = ctypes.windll.user32 if os.name == "nt" else None


def instancia_unica():
    ctypes.windll.kernel32.CreateMutexW(None, False, "OverlayBateriaRazer_besh")
    return ctypes.windll.kernel32.GetLastError() != 183


def hilo_atajos(cola):
    MOD = 0x0002 | 0x0001 | 0x4000  # Ctrl + Alt + NOREPEAT
    teclas = {1: (0x42, "toggle"), 2: (0x4D, "mover"), 3: (0x51, "salir")}
    for i, (vk, _) in teclas.items():
        if not user32.RegisterHotKey(None, i, MOD, vk):
            log.warning("No se pudo registrar el atajo %d", i)
    msg = wintypes.MSG()
    while user32.GetMessageW(ctypes.byref(msg), None, 0, 0) != 0:
        if msg.message == 0x0312 and msg.wParam in teclas:
            cola.put(teclas[msg.wParam][1])


# ----------------- Overlay -----------------
def overlay():
    import tkinter as tk

    try:
        ctypes.windll.shcore.SetProcessDpiAwareness(1)
    except Exception:
        pass

    root = tk.Tk()
    root.overrideredirect(True)
    root.attributes("-topmost", True)
    root.attributes("-alpha", OPACIDAD)
    root.configure(bg="#111111")
    lbl = tk.Label(root, text="Mouse …", font=FUENTE, fg="#cccccc",
                   bg="#111111", padx=10, pady=4)
    lbl.pack()

    estado = {"esquina": ESQUINA_INICIAL, "visible": True,
              "dato": None, "ultimo_ok": None}
    cola = queue.Queue()

    def posicionar():
        root.update_idletasks()
        w, h = root.winfo_width(), root.winfo_height()
        sw, sh = root.winfo_screenwidth(), root.winfo_screenheight()
        x = MARGEN_PX if estado["esquina"] in (0, 3) else sw - w - MARGEN_PX
        y = MARGEN_PX if estado["esquina"] in (0, 1) else sh - h - MARGEN_PX
        root.geometry(f"+{x}+{y}")

    def clic_traspasable():
        hwnd = user32.GetParent(root.winfo_id())
        GWL_EXSTYLE = -20
        est = user32.GetWindowLongW(hwnd, GWL_EXSTYLE)
        # LAYERED | TRANSPARENT | TOOLWINDOW | NOACTIVATE
        user32.SetWindowLongW(hwnd, GWL_EXSTYLE,
                              est | 0x80000 | 0x20 | 0x80 | 0x08000000)

    def trabajador():
        lector = LectorBateria()
        while True:
            try:
                estado["dato"] = lector.leer()
                escribir_para_widget(estado["dato"])
            except Exception as e:
                log.exception("Error leyendo batería: %s", e)
                estado["dato"] = None
            time.sleep(INTERVALO_SEG)

    def refrescar():
        try:
            d = estado["dato"]
            if d:
                estado["ultimo_ok"] = d
            mostrar = d or estado["ultimo_ok"]
            if mostrar:
                pct, carg = mostrar
                color = "#4cd964" if pct > 50 else "#ffcc00" if pct > 20 else "#ff3b30"
                if not d:
                    color = "#777777"  # dato viejo: mouse dormido o desconectado
                lbl.config(text=f"Mouse {pct}%{' ⚡' if carg else ''}", fg=color)
            else:
                lbl.config(text="Mouse --", fg="#777777")

            while not cola.empty():
                acc = cola.get_nowait()
                if acc == "toggle":
                    estado["visible"] = not estado["visible"]
                    root.deiconify() if estado["visible"] else root.withdraw()
                elif acc == "mover":
                    estado["esquina"] = (estado["esquina"] + 1) % 4
                elif acc == "salir":
                    root.destroy()
                    return

            if estado["visible"]:
                root.attributes("-topmost", True)  # reafirma que quede encima
                posicionar()
        except Exception as e:
            log.exception("Error en refresco: %s", e)
        root.after(1000, refrescar)

    posicionar()
    clic_traspasable()
    threading.Thread(target=trabajador, daemon=True).start()
    threading.Thread(target=hilo_atajos, args=(cola,), daemon=True).start()
    root.after(500, refrescar)
    log.info("Overlay iniciado")
    root.mainloop()


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--test", action="store_true")
    ap.add_argument("--solo-widget", action="store_true")
    args = ap.parse_args()
    if args.test:
        modo_test()
    elif args.solo_widget:
        if os.name == "nt" and not instancia_unica():
            sys.exit(0)
        modo_solo_widget()
    elif os.name != "nt":
        print("El overlay es solo para Windows.")
    elif not instancia_unica():
        sys.exit(0)  # ya hay uno abierto
    else:
        overlay()
