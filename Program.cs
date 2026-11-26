using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace GlassDock
{
    public static class Program
    {
        private static Mutex _mutex;

        [STAThread]
        public static void Main(string[] args)
        {
            RunHosted(AppCatalog.AppDir);
        }

        [STAThread]
        public static void RunHosted(string appDir)
        {
            if (!string.IsNullOrEmpty(appDir))
            {
                AppCatalog.AppDir = appDir;
            }
            bool createdNew;
            _mutex = new Mutex(true, "Global\\GlassDock_SingleInstance_Gokhan", out createdNew);
            if (!createdNew)
            {
                return;
            }

            NativeMethods.EnablePerMonitorDpi();

            // Hide only the PowerShell host console window (not WPF windows)
            try
            {
                IntPtr conHwnd = NativeMethods.GetConsoleWindow();
                if (conHwnd != IntPtr.Zero)
                {
                    NativeMethods.ShowWindow(conHwnd, NativeMethods.SW_HIDE);
                }
            }
            catch { }

            AppDomain.CurrentDomain.ProcessExit += delegate
            {
                try { NativeMethods.SetWindowsTaskbarVisible(true); } catch { }
            };
            AppDomain.CurrentDomain.UnhandledException += delegate
            {
                try { NativeMethods.SetWindowsTaskbarVisible(true); } catch { }
            };

            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            app.SessionEnding += delegate
            {
                try { NativeMethods.SetWindowsTaskbarVisible(true); } catch { }
            };

            // Apply sleek dark macOS-style ContextMenu & ScrollBar theme
            ApplyDarkGlassStyles(app);

            DockWindow dock = new DockWindow();
            app.MainWindow = dock;
            app.Run(dock);
        }

        private static void ApplyDarkGlassStyles(Application app)
        {
            string xaml = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
    <Style TargetType='{x:Type ContextMenu}'>
        <Setter Property='SnapsToDevicePixels' Value='True'/>
        <Setter Property='OverridesDefaultStyle' Value='True'/>
        <Setter Property='HasDropShadow' Value='True'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='{x:Type ContextMenu}'>
                    <Border Background='#EA1A1D26' BorderBrush='#40FFFFFF' BorderThickness='1' CornerRadius='12' Padding='5'>
                        <StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/>
                    </Border>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>
    <Style TargetType='{x:Type MenuItem}'>
        <Setter Property='Foreground' Value='#F2FFFFFF'/>
        <Setter Property='FontFamily' Value='Segoe UI'/>
        <Setter Property='FontSize' Value='12.5'/>
        <Setter Property='OverridesDefaultStyle' Value='True'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='{x:Type MenuItem}'>
                    <Border x:Name='Bg' Background='Transparent' CornerRadius='7' Padding='12,6' Margin='1'>
                        <ContentPresenter ContentSource='Header' RecognizesAccessKey='True'/>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property='IsHighlighted' Value='True'>
                            <Setter TargetName='Bg' Property='Background' Value='#CC0A84FF'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>
    <Style TargetType='{x:Type Separator}'>
        <Setter Property='Height' Value='1'/>
        <Setter Property='Margin' Value='8,4'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='{x:Type Separator}'>
                    <Border Background='#28FFFFFF' Height='1'/>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>
    <Style TargetType='{x:Type ScrollBar}'>
        <Setter Property='Width' Value='6'/>
        <Setter Property='Background' Value='Transparent'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='{x:Type ScrollBar}'>
                    <Grid Background='Transparent'>
                        <Track x:Name='PART_Track' IsDirectionReversed='True'>
                            <Track.Thumb>
                                <Thumb>
                                    <Thumb.Template>
                                        <ControlTemplate TargetType='{x:Type Thumb}'>
                                            <Border Background='#50FFFFFF' CornerRadius='3'/>
                                        </ControlTemplate>
                                    </Thumb.Template>
                                </Thumb>
                            </Track.Thumb>
                        </Track>
                    </Grid>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>
</ResourceDictionary>";
            try
            {
                ResourceDictionary dict = (ResourceDictionary)XamlReader.Parse(xaml);
                app.Resources.MergedDictionaries.Add(dict);
            }
            catch { }
        }
    }
}
