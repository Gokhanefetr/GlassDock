using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Threading;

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
                try
                {
                    string logFile = Path.Combine(AppCatalog.AppDir, "glassdock.log");
                    File.AppendAllText(logFile, string.Format("{0:s} Another GlassDock instance is already running (mutex busy).{1}", DateTime.Now, Environment.NewLine));
                }
                catch { }
                try { _mutex.Dispose(); } catch { }
                return;
            }

            try
            {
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
                AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs ex)
                {
                    try { LogError("UnhandledException", ex.ExceptionObject as Exception); } catch { }
                    try { NativeMethods.SetWindowsTaskbarVisible(true); } catch { }
                };

                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnMainWindowClose;
                app.SessionEnding += delegate
                {
                    try { NativeMethods.SetWindowsTaskbarVisible(true); } catch { }
                };
                app.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs ex)
                {
                    LogError("DispatcherUnhandledException", ex.Exception);
                    ex.Handled = true;
                };

                ApplyDarkGlassStyles(app);

                DockWindow dock = new DockWindow();
                app.MainWindow = dock;
                app.Run(dock);
            }
            finally
            {
                try { _mutex.ReleaseMutex(); } catch { }
                try { _mutex.Dispose(); } catch { }
                GC.KeepAlive(_mutex);
            }
        }

        public static void LogError(string context, Exception ex)
        {
            try
            {
                string logFile = Path.Combine(AppCatalog.AppDir, "glassdock.log");
                File.AppendAllText(logFile, string.Format("{0:s} [{1}] {2}{3}",
                    DateTime.Now, context, ex != null ? ex.ToString() : "unknown", Environment.NewLine));
            }
            catch { }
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
                    <Border Background='#F0181B24' BorderBrush='#42FFFFFF' BorderThickness='1' CornerRadius='12' Padding='5'>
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
                    <Grid>
                        <Border x:Name='Bg' Background='Transparent' CornerRadius='7' Padding='11,6' Margin='1'>
                            <Grid>
                                <Grid.ColumnDefinitions>
                                    <ColumnDefinition Width='*'/>
                                    <ColumnDefinition Width='Auto'/>
                                </Grid.ColumnDefinitions>
                                <ContentPresenter Grid.Column='0' ContentSource='Header' RecognizesAccessKey='True' VerticalAlignment='Center'/>
                                <TextBlock x:Name='Arrow' Grid.Column='1' Text='&#xE76C;' FontFamily='Segoe MDL2 Assets' FontSize='9'
                                           Foreground='#AAFFFFFF' VerticalAlignment='Center' Margin='14,0,0,0' Visibility='Collapsed'/>
                            </Grid>
                        </Border>
                        <Popup x:Name='PART_Popup' Placement='Right' HorizontalOffset='-2' VerticalOffset='-5'
                               IsOpen='{TemplateBinding IsSubmenuOpen}' AllowsTransparency='True' Focusable='False'
                               PopupAnimation='Fade'>
                            <Border Background='#F2181B24' BorderBrush='#42FFFFFF' BorderThickness='1' CornerRadius='12' Padding='5'>
                                <StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/>
                            </Border>
                        </Popup>
                    </Grid>
                    <ControlTemplate.Triggers>
                        <Trigger Property='HasItems' Value='True'>
                            <Setter TargetName='Arrow' Property='Visibility' Value='Visible'/>
                        </Trigger>
                        <Trigger Property='IsHighlighted' Value='True'>
                            <Setter TargetName='Bg' Property='Background' Value='#CC0A84FF'/>
                        </Trigger>
                        <Trigger Property='IsEnabled' Value='False'>
                            <Setter Property='Foreground' Value='#66FFFFFF'/>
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
