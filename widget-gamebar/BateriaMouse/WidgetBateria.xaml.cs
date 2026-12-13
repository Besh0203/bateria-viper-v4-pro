using System;
using Windows.Storage;
using Windows.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;

namespace BateriaMouse
{
    public sealed partial class WidgetBateria : Page
    {
        private readonly DispatcherTimer timer = new DispatcherTimer();
        private const int SEGUNDOS_VIEJO = 120; // si el dato es más viejo, se pinta gris

        private static readonly SolidColorBrush Verde = new SolidColorBrush(Color.FromArgb(255, 76, 217, 100));
        private static readonly SolidColorBrush Amarillo = new SolidColorBrush(Color.FromArgb(255, 255, 204, 0));
        private static readonly SolidColorBrush Rojo = new SolidColorBrush(Color.FromArgb(255, 255, 59, 48));
        private static readonly SolidColorBrush Gris = new SolidColorBrush(Color.FromArgb(255, 119, 119, 119));

        public WidgetBateria()
        {
            InitializeComponent();
            timer.Interval = TimeSpan.FromSeconds(2);
            timer.Tick += async (s, e) => await Actualizar();
            timer.Start();
            _ = Actualizar();
        }

        private async System.Threading.Tasks.Task Actualizar()
        {
            try
            {
                var item = await ApplicationData.Current.LocalFolder.TryGetItemAsync("bateria.txt");
                if (item == null)
                {
                    Texto.Text = "Mouse --";
                    Texto.Foreground = Gris;
                    return;
                }

                string txt = await FileIO.ReadTextAsync((StorageFile)item);
                string[] p = txt.Trim().Split(';');
                int pct = int.Parse(p[0]);
                bool cargando = p[1] == "1";
                long hora = long.Parse(p[2]);
                long ahora = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

                Texto.Text = "Mouse " + pct + "%" + (cargando ? " ⚡" : "");
                if (ahora - hora > SEGUNDOS_VIEJO)
                    Texto.Foreground = Gris;
                else if (pct > 50)
                    Texto.Foreground = Verde;
                else if (pct > 20)
                    Texto.Foreground = Amarillo;
                else
                    Texto.Foreground = Rojo;
            }
            catch
            {
                // Archivo ocupado o mal formado: se deja el último valor y se reintenta en 2 s
            }
        }
    }
}
