using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace BateriaViper
{
    internal static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            bool prueba = args.Any(a => a.Equals("--prueba", StringComparison.OrdinalIgnoreCase) || a.Equals("--test", StringComparison.OrdinalIgnoreCase));
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (prueba) { App.MostrarPrueba(new Lector()); return; }

            using (var mutex = new Mutex(true, "BateriaViper_UnaSolaInstancia", out bool primera))
            {
                if (!primera)
                {
                    MessageBox.Show("BateriaViper ya está abierto. Búscalo en los íconos de la barra de tareas (junto al reloj).",
                        "BateriaViper", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                Application.Run(new App());
            }
        }
    }

    internal sealed class App : ApplicationContext
    {
        // Paquete del widget de Xbox Game Bar (proyecto BateriaMouse). Si no está instalado, se ignora.
        const string PackageFamily = "BateriaMouse_c7ybykqv90hvj";
        const int MinutosRecordarDormido = 10;

        readonly Config cfg = Config.Cargar();
        readonly Lector lector = new Lector();
        readonly Overlay juego = new Overlay();   // número flotante, siempre encima
        readonly Overlay panel = new Overlay();   // panel de escritorio
        Overlay overlay => juego;
        TrackBar barTam;
        Action actualizarRotulos;
        readonly NotifyIcon tray = new NotifyIcon();
        readonly System.Windows.Forms.Timer timerLectura = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer timerEncima = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer timerRebote = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer timerGuardar = new System.Windows.Forms.Timer { Interval = 1500 };
        ToolStripMenuItem miEstado, miMover, miMas, miAuto, miJuego, miEscritorio;
        ToolStripMenuItem[] miTam;

        int leyendo;              // 1 mientras hay una lectura en curso
        int ultimoPct = -1;       // último valor aceptado
        bool ultimoCargando;
        DateTime ultimoOk = DateTime.MinValue;
        int sospechosas;          // lecturas raras seguidas (0% falso, saltos)
        int faltas;               // lecturas seguidas sin receptor
        string ultimoDetalle = "";

        public App()
        {
            Directory.CreateDirectory(Config.Carpeta);
            Config.Log("Inicio " + Application.ProductVersion);

            if (cfg.PrimeraVez)
            {
                try { Config.AutoInicio = true; } catch { }
                cfg.Guardar();
            }
            else if (Config.AutoInicio)
            {
                try { Config.AutoInicio = true; } catch { }   // actualiza la ruta si moviste el .exe
            }

            Overlay.BateriaAColor = cfg.ColorJuego;
            ArmarMenu();
            juego.MenuContextual = panel.MenuContextual = tray.ContextMenuStrip;
            juego.Movida += () => { GuardarPosicion(); cfg.Guardar(); };
            panel.Movida += () => { GuardarPosicion(); cfg.Guardar(); };
            panel.EscalaCambiada += () =>
            {
                cfg.EscalaPanelPct = Math.Max(50, Math.Min(300, (int)Math.Round(panel.EscalaPanel * 100)));
                if (barTam != null && barTam.Value != cfg.EscalaPanelPct) barTam.Value = cfg.EscalaPanelPct;
                actualizarRotulos?.Invoke();
                timerGuardar.Stop(); timerGuardar.Start();   // guarda un momento después de dejar de girar la rueda
            };
            juego.CambioDispositivos += () => { timerRebote.Stop(); timerRebote.Start(); };
            juego.Atajo += AlternarJuego;

            using (var s = typeof(App).Assembly.GetManifestResourceStream("app.ico"))
                tray.Icon = s != null ? new Icon(s) : SystemIcons.Application;
            tray.Text = "Batería Viper V4 Pro: leyendo…";
            tray.Visible = true;
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) LeerAhora(); };

            juego.Show();
            panel.Show();
            AplicarEstiloPanel();
            panel.ModoPanel = true;
            Posicionar();
            juego.Mostrar("--%", Color.White, cfg.Tamano, false, -1);
            juego.Visible = !cfg.Oculto;
            panel.Visible = cfg.Escritorio;
            if (!juego.RegistrarAtajo((Keys)cfg.Tecla))
            {
                Config.Log("No se pudo registrar Ctrl+Alt+" + cfg.Tecla + " (otro programa lo usa)");
                tray.ShowBalloonTip(6000, "BateriaViper", "Otro programa ya usa Ctrl+Alt+" + cfg.Tecla + ". Cámbialo en config.ini (tecla_atajo).", ToolTipIcon.Warning);
            }

            timerLectura.Interval = cfg.IntervaloSeg * 1000;
            timerLectura.Tick += (s, e) => LeerAhora();
            timerLectura.Start();

            timerEncima.Interval = 3000;
            timerEncima.Tick += (s, e) => overlay.Reafirmar();
            timerEncima.Start();

            timerGuardar.Tick += (s, e) => { timerGuardar.Stop(); cfg.Guardar(); };
            timerRebote.Interval = 2500;   // tras conectar/desconectar USB, espera a que Windows termine
            timerRebote.Tick += (s, e) => { timerRebote.Stop(); LeerAhora(); };

            if (cfg.PrimeraVez)
                tray.ShowBalloonTip(6000, "BateriaViper", "Listo. Ctrl+Alt+" + cfg.Tecla + " muestra u oculta el número en el juego. Clic derecho aquí para más opciones.", ToolTipIcon.Info);

            LeerAhora();
        }

        // ------------------------------------------------------------------ lectura
        void LeerAhora()
        {
            if (Interlocked.Exchange(ref leyendo, 1) == 1) return;
            Task.Run(() =>
            {
                Lectura r;
                try { r = lector.Leer(); }
                catch (Exception e) { r = new Lectura { Estado = Estado.SinRespuesta, Detalle = e.Message }; }
                try { overlay.BeginInvoke((Action)(() => Procesar(r))); } catch { }
                Interlocked.Exchange(ref leyendo, 0);
            });
        }

        void Procesar(Lectura r)
        {
            if (r.Detalle != ultimoDetalle) { Config.Log($"{r.Estado}  {r.Porcentaje}% crudo={r.ValorCrudo} cargando={r.Cargando}  {r.Detalle}"); ultimoDetalle = r.Detalle; }

            switch (r.Estado)
            {
                case Estado.Ok:
                    faltas = 0;
                    if (EsSospechosa(r))
                    {
                        sospechosas++;
                        Config.Log($"Lectura rara ignorada ({sospechosas}): {r.Porcentaje}% (antes {ultimoPct}%)");
                        if (sospechosas < 3) break;   // a la tercera seguida se acepta: debe ser real
                    }
                    sospechosas = 0;
                    ultimoPct = r.Porcentaje;
                    ultimoCargando = r.Cargando;
                    ultimoOk = DateTime.Now;
                    EscribirParaWidget();
                    break;

                case Estado.SinDispositivo:
                    if (++faltas >= 2) { ultimoPct = -1; }   // 2 seguidas: el receptor de verdad no está
                    break;

                case Estado.SinRespuesta:
                    faltas = 0;
                    // Mouse dormido: se mantiene el último valor bueno un rato en vez de mostrar --%
                    if ((DateTime.Now - ultimoOk).TotalMinutes > MinutosRecordarDormido) ultimoPct = -1;
                    break;
            }
            Pintar(r);
        }

        bool EsSospechosa(Lectura r)
        {
            if (ultimoPct < 0 || r.Cargando) return false;
            bool reciente = (DateTime.Now - ultimoOk).TotalMinutes < 30;
            if (r.Porcentaje == 0 && ultimoPct > 5 && reciente) return true;            // 0% falso del receptor
            if (ultimoPct - r.Porcentaje > 25 && reciente) return true;                // caída imposible en minutos
            return false;
        }

        void Pintar(Lectura r)
        {
            string t;
            Color c = Color.White;
            if (ultimoPct < 0) t = "--%";
            else
            {
                t = ultimoPct + "%";
            }
            juego.Mostrar(t, c, cfg.Tamano, Rayo(), ultimoPct);
            panel.DatosPanel(ultimoPct, ultimoPct >= 0 && ultimoCargando, ColorAnillo());
            IconoBandeja();

            string estado = ultimoPct < 0
                ? (r.Estado == Estado.SinDispositivo ? "Receptor no encontrado" : "Sin lectura (mouse apagado o dormido)")
                : $"{ultimoPct}%{(ultimoCargando ? " (cargando)" : "")} · leído {ultimoOk:h:mm tt}";
            miEstado.Text = "Viper V4 Pro: " + estado;
            string tip = "Batería " + estado;
            tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
        }

        void EscribirParaWidget()
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages", PackageFamily, "LocalState");
                if (!Directory.Exists(dir)) return;
                string fin = Path.Combine(dir, "bateria.txt"), tmp = fin + ".tmp";
                long ahora = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalSeconds;
                File.WriteAllText(tmp, $"{ultimoPct};{(ultimoCargando ? 1 : 0)};{ahora};{(cfg.ColorWidget ? 1 : 0)}");
                if (File.Exists(fin)) File.Replace(tmp, fin, null); else File.Move(tmp, fin);
            }
            catch { }
        }

        // ------------------------------------------------------------------ ventana
        void Posicionar()
        {
            var area = Screen.PrimaryScreen.WorkingArea;
            juego.Location = Ubicar(cfg.X, cfg.Y, new Point(area.Right - 90, area.Top + 8));
            panel.Location = Ubicar(cfg.PX, cfg.PY, new Point(area.Right - 180, area.Bottom - 210));
        }

        static Point Ubicar(int x, int y, Point def)
        {
            var p = x == int.MinValue ? def : new Point(x, y);
            return Screen.AllScreens.Any(sc => sc.Bounds.Contains(p.X + 10, p.Y + 10)) ? p : def;
        }

        void GuardarPosicion()
        {
            cfg.X = juego.Left; cfg.Y = juego.Top;
            cfg.PX = panel.Left; cfg.PY = panel.Top;
        }

        void AlternarJuego()
        {
            cfg.Oculto = !cfg.Oculto;
            juego.Visible = !cfg.Oculto;
            if (!cfg.Oculto) juego.Reafirmar();
            miJuego.Checked = !cfg.Oculto;
            cfg.Guardar();
        }

        void AplicarEstiloPanel()
        {
            panel.EscalaPanel = cfg.EscalaPanelPct / 100f;
            panel.AlphaFondo = (int)Math.Round(245 * cfg.FondoPanelPct / 100.0);
            if (panel.ModoPanel) panel.Dibujar();
        }

        void AlternarPanel()
        {
            cfg.Escritorio = !cfg.Escritorio;
            panel.Visible = cfg.Escritorio;
            miEscritorio.Checked = cfg.Escritorio;
            cfg.Guardar();
        }

        Color ColorAnillo() => ultimoPct < 0 ? Color.Gray
            : !cfg.ColorPanel ? Color.FromArgb(235, 235, 235)
            : ultimoCargando ? Color.FromArgb(255, 204, 0)
            : ultimoPct > 50 ? Panel.VerdeRazer : ultimoPct > 20 ? Color.FromArgb(255, 204, 0) : Color.FromArgb(255, 69, 58);

        // ------------------------------------------------------------------ menú
        void ArmarMenu()
        {
            var m = new ContextMenuStrip();
            miEstado = new ToolStripMenuItem("Viper V4 Pro: leyendo…") { Enabled = false };
            m.Items.Add(miEstado);
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Leer ahora", null, (s, e) => LeerAhora());
            m.Items.Add("Prueba de lectura (detalle)", null, (s, e) => MostrarPrueba(lector));
            m.Items.Add(new ToolStripSeparator());

            miJuego = new ToolStripMenuItem("Número de juego (Ctrl+Alt+" + cfg.Tecla + ")", null, (s, e) => AlternarJuego()) { Checked = !cfg.Oculto };
            miEscritorio = new ToolStripMenuItem("Panel de escritorio", null, (s, e) => AlternarPanel()) { Checked = cfg.Escritorio };
            m.Items.Add(miJuego);
            m.Items.Add(miEscritorio);

            // Barras deslizables (como la del brillo) para el panel
            var opPanel = new ToolStripMenuItem("Opciones del panel");
            var lblFondo = new ToolStripLabel();
            var barFondo = new TrackBar { Minimum = 0, Maximum = 100, Value = cfg.FondoPanelPct, TickStyle = TickStyle.None, AutoSize = false, Width = 220, Height = 28, BackColor = SystemColors.Menu };
            var lblTam = new ToolStripLabel();
            barTam = new TrackBar { Minimum = 50, Maximum = 300, Value = cfg.EscalaPanelPct, TickStyle = TickStyle.None, AutoSize = false, Width = 220, Height = 28, BackColor = SystemColors.Menu };
            Action rotulos = () =>
            {
                lblFondo.Text = "Fondo: " + (cfg.FondoPanelPct == 0 ? "sin fondo" : cfg.FondoPanelPct + " %");
                lblTam.Text = "Tamaño: " + cfg.EscalaPanelPct + " %  (también con la rueda o la esquina)";
            };
            rotulos();
            barFondo.ValueChanged += (s, e) => { cfg.FondoPanelPct = barFondo.Value; rotulos(); AplicarEstiloPanel(); };
            barTam.ValueChanged += (s, e) => { cfg.EscalaPanelPct = barTam.Value; rotulos(); AplicarEstiloPanel(); };
            actualizarRotulos = rotulos;
            opPanel.DropDownItems.Add(lblFondo);
            opPanel.DropDownItems.Add(new ToolStripControlHost(barFondo) { AutoSize = false, Width = 230, Height = 30 });
            opPanel.DropDownItems.Add(new ToolStripSeparator());
            opPanel.DropDownItems.Add(lblTam);
            opPanel.DropDownItems.Add(new ToolStripControlHost(barTam) { AutoSize = false, Width = 230, Height = 30 });
            opPanel.DropDown.Closing += (s, e) => cfg.Guardar();
            m.Items.Add(opPanel);

            miMover = new ToolStripMenuItem("Mover número de juego (arrástralo)", null, (s, e) =>
            {
                overlay.ModoMover = !overlay.ModoMover;
                miMover.Checked = overlay.ModoMover;
                if (overlay.ModoMover && !overlay.Visible) { overlay.Visible = true; cfg.Oculto = false; miJuego.Checked = true; }
                if (!overlay.ModoMover) { GuardarPosicion(); cfg.Guardar(); }
            });
            m.Items.Add(miMover);

            var tam = new ToolStripMenuItem("Tamaño del número de juego");
            string[] nombres = { "Pequeño", "Mediano", "Grande" };
            miTam = new ToolStripMenuItem[3];
            for (int i = 0; i < 3; i++)
            {
                int k = i;
                miTam[i] = new ToolStripMenuItem(nombres[i], null, (s, e) =>
                {
                    cfg.Tamano = k; cfg.Guardar();
                    for (int j = 0; j < 3; j++) miTam[j].Checked = j == k;
                    juego.Mostrar(TextoActual(), ColorActual(), cfg.Tamano, Rayo(), ultimoPct);
                }) { Checked = i == cfg.Tamano };
                tam.DropDownItems.Add(miTam[i]);
            }
            m.Items.Add(tam);

            // Batería a color: cada vista se elige por separado
            var color = new ToolStripMenuItem("Batería a color (verde / amarillo / rojo)");
            ToolStripMenuItem miCJuego = null, miCPanel = null, miCWidget = null;
            miCJuego = new ToolStripMenuItem("Número de juego (overlay)", null, (s, e) =>
            {
                cfg.ColorJuego = !cfg.ColorJuego; miCJuego.Checked = cfg.ColorJuego; cfg.Guardar();
                Overlay.BateriaAColor = cfg.ColorJuego;
                juego.Dibujar();
            }) { Checked = cfg.ColorJuego };
            miCPanel = new ToolStripMenuItem("Panel de escritorio (Windows)", null, (s, e) =>
            {
                cfg.ColorPanel = !cfg.ColorPanel; miCPanel.Checked = cfg.ColorPanel; cfg.Guardar();
                Repintar();
            }) { Checked = cfg.ColorPanel };
            miCWidget = new ToolStripMenuItem("Widget de Game Bar", null, (s, e) =>
            {
                cfg.ColorWidget = !cfg.ColorWidget; miCWidget.Checked = cfg.ColorWidget; cfg.Guardar();
                if (ultimoPct >= 0) EscribirParaWidget();
            }) { Checked = cfg.ColorWidget };
            foreach (var it in new[] { miCJuego, miCPanel, miCWidget }) color.DropDownItems.Add(it);
            color.DropDownItems.Add(new ToolStripSeparator());
            color.DropDownItems.Add("Todas a color", null, (s, e) => PonerColor(true, miCJuego, miCPanel, miCWidget));
            color.DropDownItems.Add("Todas blancas", null, (s, e) => PonerColor(false, miCJuego, miCPanel, miCWidget));
            color.DropDown.Closing += (s, e) => { if (e.CloseReason == ToolStripDropDownCloseReason.ItemClicked) e.Cancel = true; };   // queda abierto para marcar varias
            m.Items.Add(color);

            miMas = new ToolStripMenuItem("Mostrar rayo cuando está cargando", null, (s, e) =>
            { cfg.MasAlCargar = !cfg.MasAlCargar; miMas.Checked = cfg.MasAlCargar; cfg.Guardar(); Repintar(); }) { Checked = cfg.MasAlCargar };
            m.Items.Add(miMas);


            m.Items.Add(new ToolStripSeparator());
            miAuto = new ToolStripMenuItem("Iniciar con Windows", null, (s, e) =>
            {
                try { Config.AutoInicio = !Config.AutoInicio; } catch (Exception ex) { MessageBox.Show(ex.Message); }
                miAuto.Checked = Config.AutoInicio;
            });
            m.Opening += (s, e) => miAuto.Checked = SafeAuto();
            m.Items.Add(miAuto);
            m.Items.Add("Abrir carpeta de configuración", null, (s, e) => { try { Process.Start("explorer.exe", "\"" + Config.Carpeta + "\""); } catch { } });
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add("Salir", null, (s, e) => Salir());
            tray.ContextMenuStrip = m;
        }

        void PonerColor(bool v, ToolStripMenuItem j, ToolStripMenuItem p, ToolStripMenuItem w)
        {
            cfg.ColorJuego = cfg.ColorPanel = cfg.ColorWidget = v;
            j.Checked = p.Checked = w.Checked = v;
            cfg.Guardar();
            Overlay.BateriaAColor = v;
            Repintar();
            juego.Dibujar();
            if (ultimoPct >= 0) EscribirParaWidget();
        }

        static bool SafeAuto() { try { return Config.AutoInicio; } catch { return false; } }

        string TextoActual() => ultimoPct < 0 ? "--%" : ultimoPct + "%";
        bool Rayo() => ultimoPct >= 0 && ultimoCargando && cfg.MasAlCargar;
        Color ColorActual() => Color.White;   // el número siempre blanco; el color va en la batería
        void Repintar() { juego.Mostrar(TextoActual(), ColorActual(), cfg.Tamano, Rayo(), ultimoPct); panel.DatosPanel(ultimoPct, ultimoPct >= 0 && ultimoCargando, ColorAnillo()); IconoBandeja(); }

        // ------------------------------------------------------------------ ícono con el número
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
        IntPtr iconoActual = IntPtr.Zero;
        string iconoClave = null;

        void IconoBandeja()
        {
            string txt = ultimoPct < 0 ? "--" : ultimoPct.ToString();
            bool r = Rayo();
            string clave = txt + (r ? "c" : "");
            if (clave == iconoClave) return;      // solo se regenera si cambió
            iconoClave = clave;
            const int n = 32;
            using (var bmp = new Bitmap(n, n, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(bmp))
            using (var fam = new FontFamily("Segoe UI"))
            using (var path = new System.Drawing.Drawing2D.GraphicsPath())
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                float em = txt.Length >= 3 ? 17f : 24f;
                path.AddString(txt, fam, (int)FontStyle.Bold, em, Point.Empty, StringFormat.GenericTypographic);
                var b = path.GetBounds();
                using (var m = new System.Drawing.Drawing2D.Matrix())
                {
                    m.Translate((n - b.Width) / 2f - b.X, (n - (r ? 5 : 0) - b.Height) / 2f - b.Y);
                    path.Transform(m);
                }
                using (var pen = new Pen(Color.Black, 4f) { LineJoin = System.Drawing.Drawing2D.LineJoin.Round }) g.DrawPath(pen, path);
                using (var br = new SolidBrush(ColorActual())) g.FillPath(br, path);
                if (r)
                    using (var by = new SolidBrush(Color.FromArgb(255, 214, 10))) g.FillRectangle(by, 4, n - 5, n - 8, 4);   // barra amarilla = cargando
                IntPtr h = bmp.GetHicon();
                tray.Icon = Icon.FromHandle(h);
                if (iconoActual != IntPtr.Zero) DestroyIcon(iconoActual);   // libera el ícono anterior (sin fugas)
                iconoActual = h;
            }
        }

        void Salir()
        {
            GuardarPosicion();
            cfg.Guardar();
            tray.Visible = false;
            timerLectura.Stop(); timerEncima.Stop();
            Config.Log("Salir");
            ExitThread();
        }

        // ------------------------------------------------------------------ prueba
        public static void MostrarPrueba(Lector lector)
        {
            var r = lector.Leer();
            string txt;
            if (r.Estado == Estado.Ok)
                txt = $"Batería: {r.Porcentaje}%{(r.Cargando ? " (cargando)" : "")}\n" +
                      $"Valor crudo del mouse: {r.ValorCrudo} de 255  →  {r.ValorCrudo} ÷ 255 × 100 = {r.ValorCrudo / 255.0 * 100:0.0}%\n" +
                      $"{r.Detalle}\n\n" +
                      "Para confirmar que es real: cierra esta app, abre synapse.razer.com en Chrome y compara el número.";
            else
                txt = (r.Estado == Estado.SinDispositivo ? "No se encontró el receptor del Viper V4 Pro.\n" : "El mouse no respondió (¿apagado o dormido? muévelo y prueba de nuevo).\n") + r.Detalle;
            txt += "\n\n" + Lector.Diagnostico();
            Config.Log("Prueba: " + txt.Replace("\n", " | "));
            MessageBox.Show(txt, "Prueba de lectura – BateriaViper", MessageBoxButtons.OK,
                r.Estado == Estado.Ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }
    }
}
