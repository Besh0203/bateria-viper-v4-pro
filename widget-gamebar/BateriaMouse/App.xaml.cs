using System;
using Microsoft.Gaming.XboxGameBar;
using Windows.ApplicationModel.Activation;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Navigation;

namespace BateriaMouse
{
    sealed partial class App : Application
    {
        private XboxGameBarWidget widget = null;

        public App()
        {
            InitializeComponent();
        }

        // Si se abre como app normal (F5), muestra el mismo widget en una ventana
        protected override void OnLaunched(LaunchActivatedEventArgs e)
        {
            if (!(Window.Current.Content is Frame rootFrame))
            {
                rootFrame = new Frame();
                rootFrame.NavigationFailed += OnNavigationFailed;
                Window.Current.Content = rootFrame;
            }
            if (rootFrame.Content == null)
                rootFrame.Navigate(typeof(WidgetBateria), e.Arguments);
            Window.Current.Activate();
        }

        // Activación desde la Xbox Game Bar
        protected override void OnActivated(IActivatedEventArgs args)
        {
            XboxGameBarWidgetActivatedEventArgs widgetArgs = null;
            if (args.Kind == ActivationKind.Protocol)
            {
                var protocolArgs = args as IProtocolActivatedEventArgs;
                if (protocolArgs.Uri.Scheme.Equals("ms-gamebarwidget"))
                    widgetArgs = args as XboxGameBarWidgetActivatedEventArgs;
            }

            if (widgetArgs != null && widgetArgs.IsLaunchActivation)
            {
                var rootFrame = new Frame();
                rootFrame.NavigationFailed += OnNavigationFailed;
                Window.Current.Content = rootFrame;

                widget = new XboxGameBarWidget(widgetArgs, Window.Current.CoreWindow, rootFrame);
                rootFrame.Navigate(typeof(WidgetBateria), null);

                Window.Current.Closed += (s, e) => { widget = null; };
                Window.Current.Activate();
            }
        }

        void OnNavigationFailed(object sender, NavigationFailedEventArgs e)
        {
            throw new Exception("No se pudo cargar la página " + e.SourcePageType.FullName);
        }
    }
}
