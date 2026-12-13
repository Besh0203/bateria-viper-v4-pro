using System;
using Windows.Storage;
using Windows.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;

namespace BateriaMouse
{
    /// <summary>Lee bateria.txt ("porcentaje;cargando;hora") que escribe BateriaViper y lo muestra.</summary>
    public sealed partial class WidgetBateria : Page
    {
        private readonly DispatcherTimer timer = new DispatcherTimer();
        private const int SEGUNDOS_VIEJO = 120;      // dato más viejo que esto = gris
        private const double ANCHO_RELLENO = 20.0;   // ancho interno del iconito al 100 %

        private static readonly SolidColorBrush Blanco = new SolidColorBrush(Colors.White);
        private static readonly SolidColorBrush Gris = new SolidColorBrush(Color.FromArgb(255, 150, 150, 150));
        private static readonly SolidColorBrush Verde = new SolidColorBrush(Color.FromArgb(255, 76, 217, 100));
        private static readonly SolidColorBrush Amarillo = new SolidColorBrush(Color.FromArgb(255, 255, 204, 0));
        private static readonly SolidColorBrush BlancoRelleno = new SolidColorBrush(Color.FromArgb(235, 235, 235, 235));
        private static readonly SolidColorBrush Rojo = new SolidColorBrush(Color.FromArgb(255, 255, 69, 58));

        public WidgetBateria()
        {
            InitializeComponent();
            timer.Interval = TimeSpan.FromSeconds(5);
            timer.Tick += async (s, e) => await Actualizar();
            timer.Start();
            _ = Actualizar();
        }

        private void PonerTexto(string t)
        {
            Texto.Text = O1.Text = O2.Text = O3.Text = O4.Text = t;
        }

        private async System.Threading.Tasks.Task Actualizar()
        {
            try
            {
                var item = await ApplicationData.Current.LocalFolder.TryGetItemAsync("bateria.txt");
                if (item == null) { SinDato(); return; }

                string[] p = (await FileIO.ReadTextAsync((StorageFile)item)).Trim().Split(';');
                int pct = int.Parse(p[0]);
                bool cargando = p[1] == "1";
                long hora = long.Parse(p[2]);
                bool viejo = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - hora > SEGUNDOS_VIEJO;
                bool aColor = p.Length < 4 || p[3] == "1";   // opción "Batería a color" del menú de BateriaViper

                if (pct < 0) { SinDato(); return; }
                PonerTexto(pct + "%");
                Texto.Foreground = viejo ? Gris : Blanco;
                Relleno.Width = ANCHO_RELLENO * Math.Min(100, Math.Max(0, pct)) / 100.0;
                Relleno.Fill = viejo ? Gris : !aColor ? BlancoRelleno : pct > 50 ? Verde : pct > 20 ? Amarillo : Rojo;
                Rayo.Visibility = cargando && !viejo ? Visibility.Visible : Visibility.Collapsed;
            }
            catch
            {
                // archivo ocupado: se reintenta en 5 s
            }
        }

        private void SinDato()
        {
            PonerTexto("--%");
            Texto.Foreground = Gris;
            Relleno.Width = 0;
            Rayo.Visibility = Visibility.Collapsed;
        }
    }
}
