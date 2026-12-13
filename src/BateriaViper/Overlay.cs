using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace BateriaViper
{
    /// <summary>
    /// Ventana sin bordes, con transparencia por píxel (UpdateLayeredWindow), siempre encima,
    /// que no recibe clics, no roba el foco y no sale en Alt+Tab ni en la barra de tareas.
    /// No toca el juego: es una ventana normal de Windows.
    /// </summary>
    internal sealed class Overlay : Form
    {
        const int WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80,
                  WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOPMOST = 0x8;
        const int GWL_EXSTYLE = -20;
        const int WM_NCHITTEST = 0x84, HTCAPTION = 2, HTBOTTOMRIGHT = 17, WM_SIZING = 0x214, WM_MOUSEWHEEL = 0x20A, WM_EXITSIZEMOVE = 0x232, WM_DEVICECHANGE = 0x219, WM_NCRBUTTONUP = 0xA5;
        static readonly IntPtr HWND_TOPMOST = new IntPtr(-1), HWND_NOTOPMOST = new IntPtr(-2);
        const uint SWP_NOMOVE = 0x2, SWP_NOSIZE = 0x1, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;

        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref Point pDst, ref Size sz, IntPtr src, ref Point pSrc, int key, ref BLENDFUNCTION b, int flags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);

        [StructLayout(LayoutKind.Sequential)]
        struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        struct BLENDFUNCTION { public byte Op, Flags, Alpha, Format; }

        public event Action Movida;
        public event Action EscalaCambiada;   // el usuario cambió el tamaño del panel (rueda o esquina)
        public event Action CambioDispositivos;
        public event Action Atajo;

        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        const int WM_HOTKEY = 0x312;

        /// <summary>Atajo global de Windows (RegisterHotKey): no lee el teclado, Windows solo avisa cuando se presiona esa combinación.</summary>
        public bool RegistrarAtajo(Keys tecla)
        {
            UnregisterHotKey(Handle, 1);
            return RegisterHotKey(Handle, 1, 0x0002 | 0x0001 | 0x4000 /*Ctrl+Alt, sin repetir*/, (uint)tecla);
        }

        protected override void OnFormClosed(FormClosedEventArgs e) { try { UnregisterHotKey(Handle, 1); } catch { } base.OnFormClosed(e); }
        public ContextMenuStrip MenuContextual;

        bool modoMover;
        string texto = "--%";
        Color color = Color.White;
        int tamano = 1;
        bool dibujado;
        bool modoPanel;
        int panelPct = -1;
        bool panelCarga;
        Color panelColor = Panel.VerdeRazer;
        public float EscalaPanel = 1f;
        public int AlphaFondo = 238;
        bool rayo;
        int nivel = -1;

        public Overlay()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            Size = new Size(10, 10);
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST | WS_EX_TRANSPARENT;
                return cp;
            }
        }

        public bool ModoMover
        {
            get => modoMover;
            set
            {
                modoMover = value;
                int ex = GetWindowLong(Handle, GWL_EXSTYLE);
                ex = (value || modoPanel) ? ex & ~WS_EX_TRANSPARENT : ex | WS_EX_TRANSPARENT;
                SetWindowLong(Handle, GWL_EXSTYLE, ex);
                Dibujar();
            }
        }

        /// <summary>true = panel de escritorio (no siempre encima, se arrastra); false = modo juego (solo número).</summary>
        public bool ModoPanel
        {
            get => modoPanel;
            set
            {
                modoPanel = value;
                int ex = GetWindowLong(Handle, GWL_EXSTYLE);
                ex = (value || modoMover) ? ex & ~WS_EX_TRANSPARENT : ex | WS_EX_TRANSPARENT;
                ex = value ? ex & ~WS_EX_TOPMOST : ex | WS_EX_TOPMOST;
                SetWindowLong(Handle, GWL_EXSTYLE, ex);
                TopMost = !value;
                SetWindowPos(Handle, value ? HWND_NOTOPMOST : HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                Dibujar();
            }
        }

        public void DatosPanel(int pct, bool carga, Color anillo)
        {
            if (dibujado && modoPanel && pct == panelPct && carga == panelCarga && anillo == panelColor) return;
            panelPct = pct; panelCarga = carga; panelColor = anillo;
            if (modoPanel) Dibujar();
        }

        public void Mostrar(string t, Color c, int tam, bool conRayo, int pct)
        {
            if (dibujado && t == texto && c == color && tam == tamano && conRayo == rayo && pct == nivel) return;   // no redibuja si nada cambió
            texto = t; color = c; tamano = tam; rayo = conRayo; nivel = pct;
            if (!modoPanel) Dibujar();
        }

        /// <summary>Re-afirma "siempre encima" sin activar la ventana (algunos juegos la tapan).</summary>
        public void Reafirmar()
        {
            if (Visible && !modoPanel) SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        }

        float Escala()
        {
            try { return DeviceDpi / 96f; } catch { return 1f; }
        }

        public void Dibujar()
        {
            if (!IsHandleCreated) return;
            if (modoPanel)
            {
                using (var pb = Panel.Render(Escala() * EscalaPanel, panelPct, panelCarga, panelColor, modoMover, AlphaFondo)) Aplicar(pb);
                dibujado = true;
                return;
            }
            using (var bmp = RenderJuego(texto, color, tamano, rayo, nivel, modoMover, Escala()))
            {
                    Aplicar(bmp);
                dibujado = true;
            }
        }

        public static bool BateriaAColor = true;   // false = relleno blanco sin importar el nivel

        static void DibujarBateria(Graphics g, RectangleF r, float nub, float borde, int pct)
        {
            float linea = Math.Max(1.5f, borde * 0.55f);
            var tapa = new RectangleF(r.Right + linea * 0.3f, r.Y + r.Height * 0.3f, nub, r.Height * 0.4f);
            using (var cuerpo = new GraphicsPath())
            {
                float rad = r.Height * 0.22f, d = rad * 2;
                cuerpo.AddArc(r.X, r.Y, d, d, 180, 90);
                cuerpo.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                cuerpo.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                cuerpo.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                cuerpo.CloseFigure();
                // contorno negro (legible sobre fondos claros) y luego blanco
                using (var p = new Pen(Color.FromArgb(230, 0, 0, 0), linea + borde) { LineJoin = LineJoin.Round }) { g.DrawPath(p, cuerpo); g.DrawRectangle(p, tapa.X, tapa.Y, tapa.Width, tapa.Height); }
                using (var f = new SolidBrush(Color.FromArgb(150, 0, 0, 0))) g.FillPath(f, cuerpo);
                using (var p = new Pen(Color.White, linea) { LineJoin = LineJoin.Round }) g.DrawPath(p, cuerpo);
                using (var bt = new SolidBrush(Color.White)) g.FillRectangle(bt, tapa);
            }
            if (pct > 0)
            {
                float m = linea * 1.6f;
                var dentro = new RectangleF(r.X + m, r.Y + m, (r.Width - 2 * m) * Math.Min(100, pct) / 100f, r.Height - 2 * m);
                Color c = !BateriaAColor ? Color.FromArgb(235, 235, 235)
                    : pct > 50 ? Color.FromArgb(76, 217, 100) : pct > 20 ? Color.FromArgb(255, 204, 0) : Color.FromArgb(255, 69, 58);
                using (var b = new SolidBrush(c)) g.FillRectangle(b, dentro);
            }
        }

        /// <summary>Rayo dibujado como figura (no depende de fuentes con emoji).</summary>
        static void AgregarRayo(GraphicsPath path, float px)
        {
            var t = path.GetBounds();
            float h = t.Height * 1.05f, w = h * 0.55f;
            float x = t.Right + px * 0.12f, y = t.Top - t.Height * 0.02f;
            var pts = new[]
            {
                new PointF(x + w * 0.62f, y),
                new PointF(x + w * 0.05f, y + h * 0.58f),
                new PointF(x + w * 0.45f, y + h * 0.58f),
                new PointF(x + w * 0.30f, y + h),
                new PointF(x + w * 0.95f, y + h * 0.38f),
                new PointF(x + w * 0.55f, y + h * 0.38f),
            };
            path.AddPolygon(pts);
        }

        public static Bitmap RenderJuego(string texto, Color color, int tamano, bool rayo, int nivel, bool modoMover, float escala)
        {
            float pt = new[] { 11f, 14f, 18f }[tamano];
            float px = pt * escala * 96f / 72f;
            float borde = Math.Max(2f, px / 7f);
            int pad = (int)Math.Ceiling(borde + 2 + (modoMover ? 6 * escala : 0));

            using (var fam = new FontFamily(Panel.Fuente))
            using (var path = new GraphicsPath())
            {
                var fmt = StringFormat.GenericTypographic;
                path.AddString(texto, fam, (int)FontStyle.Bold, px, Point.Empty, fmt);
                if (rayo) AgregarRayo(path, px);
                var tb = path.GetBounds();
                // Iconito de batería a la izquierda del número
                float bh = tb.Height * 0.80f, bw = bh * 1.85f, nub = bh * 0.13f, gap = px * 0.28f;
                var bat = new RectangleF(tb.X - gap - nub - bw, tb.Y + (tb.Height - bh) / 2f, bw, bh);
                var b = RectangleF.Union(tb, new RectangleF(bat.X, bat.Y, bw + nub, bh));
                int w = (int)Math.Ceiling(b.Width) + pad * 2;
                int h = (int)Math.Ceiling(b.Height) + pad * 2;
                using (var m = new Matrix())
                {
                    m.Translate(pad - b.X, pad - b.Y);
                    path.Transform(m);
                }
                bat.Offset(pad - b.X, pad - b.Y);

                var bmp = new Bitmap(Math.Max(w, 4), Math.Max(h, 4), PixelFormat.Format32bppArgb);
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                        g.Clear(Color.Transparent);
                        if (modoMover)
                        {
                            using (var fondo = new SolidBrush(Color.FromArgb(110, 20, 20, 20)))
                                g.FillRectangle(fondo, 0, 0, bmp.Width - 1, bmp.Height - 1);
                            using (var p = new Pen(Color.FromArgb(230, 76, 217, 100), 1.5f) { DashStyle = DashStyle.Dash })
                                g.DrawRectangle(p, 1, 1, bmp.Width - 3, bmp.Height - 3);
                        }
                        DibujarBateria(g, bat, nub, borde, nivel);
                        using (var pen = new Pen(Color.FromArgb(230, 0, 0, 0), borde) { LineJoin = LineJoin.Round })
                            g.DrawPath(pen, path);
                        using (var br = new SolidBrush(color))
                            g.FillPath(br, path);
                        if (rayo)
                        {
                            // repinta solo la última figura (el rayo) en amarillo
                            var tipos = path.PathTypes; var puntos = path.PathPoints;
                            int ini = puntos.Length - 6;
                            using (var bolt = new GraphicsPath())
                            {
                                var pr = new PointF[6]; Array.Copy(puntos, ini, pr, 0, 6);
                                bolt.AddPolygon(pr);
                                using (var by = new SolidBrush(Color.FromArgb(255, 214, 10))) g.FillPath(by, bolt);
                            }
                        }
                    }
                    return bmp;
                }
            }
        }

        void Aplicar(Bitmap bmp)
        {
            IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen), hb = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                hb = bmp.GetHbitmap(Color.FromArgb(0));
                old = SelectObject(mem, hb);
                var size = new Size(bmp.Width, bmp.Height);
                var src = new Point(0, 0);
                var dst = new Point(Left, Top);
                var blend = new BLENDFUNCTION { Op = 0, Flags = 0, Alpha = 255, Format = 1 /*AC_SRC_ALPHA*/ };
                UpdateLayeredWindow(Handle, screen, ref dst, ref size, mem, ref src, 0, ref blend, 2 /*ULW_ALPHA*/);
                if (Width != size.Width || Height != size.Height) Size = size;
            }
            finally
            {
                ReleaseDC(IntPtr.Zero, screen);
                if (hb != IntPtr.Zero) { SelectObject(mem, old); DeleteObject(hb); }
                DeleteDC(mem);
            }
        }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case WM_NCHITTEST when modoPanel:
                {
                    int x = unchecked((short)(long)m.LParam), y = unchecked((short)((long)m.LParam >> 16));
                    var c = PointToClient(new Point(x, y));
                    int zona = (int)(18 * Escala() * Math.Max(0.7f, EscalaPanel));
                    m.Result = (IntPtr)(c.X >= Width - zona && c.Y >= Height - zona ? HTBOTTOMRIGHT : HTCAPTION);
                    return;
                }
                case WM_SIZING when modoPanel:
                {
                    var r = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
                    float base1 = 132f * Escala();
                    EscalaPanel = Math.Max(0.5f, Math.Min(3f, (r.Right - r.Left) / base1));
                    r.Right = r.Left + (int)Math.Round(132 * Escala() * EscalaPanel);
                    r.Bottom = r.Top + (int)Math.Round(156 * Escala() * EscalaPanel);
                    Marshal.StructureToPtr(r, m.LParam, false);
                    Dibujar();
                    m.Result = (IntPtr)1;
                    return;
                }
                case WM_MOUSEWHEEL when modoPanel:
                {
                    int delta = unchecked((short)((long)m.WParam >> 16));
                    EscalaPanel = Math.Max(0.5f, Math.Min(3f, EscalaPanel * (delta > 0 ? 1.08f : 1f / 1.08f)));
                    Dibujar();
                    EscalaCambiada?.Invoke();
                    return;
                }
                case WM_NCHITTEST when modoMover:
                    m.Result = (IntPtr)HTCAPTION;   // permite arrastrar la ventana con el mouse
                    return;
                case WM_NCRBUTTONUP when modoMover || modoPanel:
                    MenuContextual?.Show(Cursor.Position);
                    return;
                case WM_EXITSIZEMOVE:
                    Movida?.Invoke();
                    if (modoPanel) EscalaCambiada?.Invoke();
                    break;
                case WM_HOTKEY:
                    Atajo?.Invoke();
                    return;
                case WM_DEVICECHANGE:
                    CambioDispositivos?.Invoke();
                    break;
            }
            base.WndProc(ref m);
        }

#if !PREVIEW
        protected override void OnDpiChanged(DpiChangedEventArgs e)
        {
            base.OnDpiChanged(e);
            Dibujar();
        }
#endif

        protected override void OnPaintBackground(PaintEventArgs e) { }
        protected override void OnPaint(PaintEventArgs e) { }
    }
}
