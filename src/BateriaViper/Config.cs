using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Microsoft.Win32;

namespace BateriaViper
{
    internal sealed class Config
    {
        public static readonly string Carpeta = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BateriaViper");
        static readonly string Archivo = Path.Combine(Carpeta, "config.ini");
        public static readonly string Registro = Path.Combine(Carpeta, "registro.txt");

        public int X = int.MinValue, Y = int.MinValue;   // MinValue = esquina superior derecha por defecto
        public int PX = int.MinValue, PY = int.MinValue;  // posición del panel de escritorio
        public bool Escritorio = true;                    // panel de escritorio visible
        public char Tecla = 'B';                          // atajo Ctrl+Alt+<tecla> para el número de juego
        public int Tamano = 1;
        public int EscalaPanelPct = 100;                  // tamaño del panel en % (50-300)
        public int FondoPanelPct = 93;                    // opacidad del fondo del panel en % (0 = sin fondo)
        public bool ColorPorNivel = true;                  // batería a color (verde/amarillo/rojo); false = siempre blanca
        public bool MasAlCargar = true;
        public bool Oculto = true;                         // número de juego oculto (se muestra con el atajo)
        public int IntervaloSeg = 30;
        public bool PrimeraVez = true;

        public static Config Cargar()
        {
            var c = new Config();
            try
            {
                if (!File.Exists(Archivo)) return c;
                c.PrimeraVez = false;
                var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var linea in File.ReadAllLines(Archivo))
                {
                    int i = linea.IndexOf('=');
                    if (i > 0) d[linea.Substring(0, i).Trim()] = linea.Substring(i + 1).Trim();
                }
                int I(string k, int def) => d.TryGetValue(k, out var v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : def;
                bool B(string k, bool def) => d.TryGetValue(k, out var v) ? v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase) : def;
                c.X = I("x", c.X); c.Y = I("y", c.Y);
                c.PX = I("panel_x", c.PX); c.PY = I("panel_y", c.PY);
                c.Escritorio = B("panel_escritorio", c.Escritorio);
                if (d.TryGetValue("tecla_atajo", out var t) && t.Length > 0 && char.IsLetterOrDigit(t[0])) c.Tecla = char.ToUpperInvariant(t[0]);
                c.Tamano = Math.Max(0, Math.Min(2, I("tamano", c.Tamano)));
                c.EscalaPanelPct = Math.Max(50, Math.Min(300, I("tamano_panel_pct", c.EscalaPanelPct)));
                c.FondoPanelPct = Math.Max(0, Math.Min(100, I("fondo_panel_pct", c.FondoPanelPct)));
                c.ColorPorNivel = B("bateria_a_color", c.ColorPorNivel);
                c.MasAlCargar = B("mas_al_cargar", c.MasAlCargar);
                c.Oculto = B("numero_juego_oculto", c.Oculto);
                c.IntervaloSeg = Math.Max(10, Math.Min(600, I("intervalo_seg", c.IntervaloSeg)));
            }
            catch { }
            return c;
        }

        public void Guardar()
        {
            try
            {
                Directory.CreateDirectory(Carpeta);
                File.WriteAllLines(Archivo, new[]
                {
                    "; Configuración de BateriaViper. Se puede editar con la app cerrada.",
                    "x=" + X, "y=" + Y,
                    "panel_x=" + PX, "panel_y=" + PY,
                    "panel_escritorio=" + (Escritorio ? 1 : 0),
                    "tecla_atajo=" + Tecla + "   ; Ctrl+Alt+esta tecla muestra/oculta el número de juego",
                    "tamano=" + Tamano + "        ; número de juego: 0 pequeño, 1 mediano, 2 grande",
                    "tamano_panel_pct=" + EscalaPanelPct + "  ; tamaño del panel en % (50-300)",
                    "fondo_panel_pct=" + FondoPanelPct + "   ; opacidad del fondo del panel en % (0 = sin fondo)",
                    "bateria_a_color=" + (ColorPorNivel ? 1 : 0) + "   ; 1 verde/amarillo/rojo según nivel, 0 siempre blanca",
                    "mas_al_cargar=" + (MasAlCargar ? 1 : 0),
                    "numero_juego_oculto=" + (Oculto ? 1 : 0),
                    "intervalo_seg=" + IntervaloSeg + "   ; cada cuánto se lee la batería (10-600)",
                });
            }
            catch { }
        }

        // ---------- Inicio con Windows (registro del usuario, sin admin) ----------
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "BateriaViper";

        public static bool AutoInicio
        {
            get
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                    return k?.GetValue(RunName) != null;
            }
            set
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) k.SetValue(RunName, "\"" + System.Windows.Forms.Application.ExecutablePath + "\"");
                    else k.DeleteValue(RunName, false);
                }
            }
        }

        public static void Log(string msg)
        {
            try
            {
                Directory.CreateDirectory(Carpeta);
                var fi = new FileInfo(Registro);
                if (fi.Exists && fi.Length > 200_000) File.Delete(Registro);
                File.AppendAllText(Registro, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + msg + Environment.NewLine);
            }
            catch { }
        }
    }
}
