using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace NourLauncher {
    internal sealed partial class Menu {
        private Grid settingsLayer,colorField,colorMarker;
        private Border settingsPanel;
        private Slider hue;
        private TextBox hex;
        private double saturation,brightness;
        private bool syncingColor;
        private bool SettingsOpen {get{return settingsLayer.Visibility==Visibility.Visible;}}

        private void BindSettings(){
            settingsLayer=Get<Grid>("SettingsLayer");
            settingsPanel=Get<Border>("SettingsPanel");
            colorField=Get<Grid>("ColorField");
            colorMarker=Get<Grid>("ColorMarker");
            hex=Get<TextBox>("ColorHex");
            hue=Get<Slider>("Hue");
            Get<Button>("SettingsButton").Click+=delegate{
                ResetPointerGesture();
                settingsLayer.Visibility=Visibility.Visible;
                Get<ScrollViewer>("SettingsScroll").ScrollToTop();
                Get<Button>("CloseSettings").Focus();
            };
            Get<Button>("CloseSettings").Click+=delegate{DismissSettings(true);};
            Window.PreviewMouseDown+=delegate(object sender,MouseButtonEventArgs e){
                if(!SettingsOpen || settingsPanel.IsMouseOver)return;
                // Consume this press so a click outside cannot also launch an app.
                DismissSettings(true);
                e.Handled=true;
            };
            Get<Button>("ResetColor").Click+=delegate{SelectColor(Preferences.DefaultColor,true);};
            AddSwatch("Midnight","#0E1722");
            AddSwatch("Graphite","#282A31");
            AddSwatch("Ocean","#144575");
            AddSwatch("Teal","#0D5859");
            AddSwatch("Forest","#22513A");
            AddSwatch("Amber","#724218");
            AddSwatch("Rose","#732F4B");
            AddSwatch("Violet","#513579");

            colorField.SizeChanged+=delegate{PositionMarker();};
            colorField.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
                colorField.Focus();
                colorField.CaptureMouse();
                PickColor(e.GetPosition(colorField));
                e.Handled=true;
            };
            colorField.MouseMove+=delegate(object sender,MouseEventArgs e){
                if(colorField.IsMouseCaptured && e.LeftButton==MouseButtonState.Pressed)
                    PickColor(e.GetPosition(colorField));
            };
            colorField.MouseLeftButtonUp+=delegate{colorField.ReleaseMouseCapture();};
            colorField.KeyDown+=delegate(object sender,KeyEventArgs e){
                double step=(Keyboard.Modifiers & ModifierKeys.Shift)!=0 ? .1 : .01;
                switch(e.Key){
                    case Key.Left:saturation=Clamp(saturation-step);break;
                    case Key.Right:saturation=Clamp(saturation+step);break;
                    case Key.Down:brightness=Clamp(brightness-step);break;
                    case Key.Up:brightness=Clamp(brightness+step);break;
                    default:return;
                }
                ApplyPicker();e.Handled=true;
            };
            hue.ValueChanged+=delegate{if(!syncingColor)ApplyPicker();};
            hex.TextChanged+=delegate{
                if(syncingColor)return;
                Color color;
                if(ParseColor(hex.Text,out color))SetColor(color,true,false);
                else Get<Border>("HexBorder").BorderBrush=BrushFor("#E5604F");
            };
            hex.KeyDown+=delegate(object sender,KeyEventArgs e){
                if(e.Key==Key.Enter){SyncHex();hex.SelectAll();e.Handled=true;}
            };
            hex.LostKeyboardFocus+=delegate{SyncHex();};
            SelectColor(Prefs.BackgroundColor,false);
        }

        private void DismissSettings(bool focusSearch){
            ResetPointerGesture();
            if(settingsPanel.IsMouseCaptureWithin)Mouse.Capture(null);
            SyncHex();
            settingsLayer.Visibility=Visibility.Collapsed;
            if(focusSearch)FocusSearch();
        }

        private void AddSwatch(string name,string value){
            var dot=new Ellipse{Width=24,Height=24,Fill=BrushFor(value),Stroke=BrushFor("#5E5E5E"),StrokeThickness=1};
            // A ring marks the colour in use.
            var ring=new Border{Width=32,Height=32,CornerRadius=new CornerRadius(16),BorderThickness=new Thickness(2),BorderBrush=Brushes.Transparent,Child=dot};
            var button=new Button{Content=ring,Tag=value,Style=(Style)settingsPanel.FindResource("NourBare"),Height=34,Cursor=Cursors.Hand,ToolTip=name+"  "+value};
            Label(button,name+" "+value);
            button.Click+=delegate{SelectColor(value,true);};
            Get<Panel>("ColorPresets").Children.Add(button);
        }

        private static bool ParseColor(string text,out Color color){
            color=Colors.Black;
            if(String.IsNullOrEmpty(text))return false;
            if(text[0]=='#')text=text.Substring(1);
            uint rgb;
            if(text.Length!=6 || !UInt32.TryParse(text,NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out rgb))return false;
            color=Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb);
            return true;
        }

        private void SelectColor(string value,bool save){
            Color color;
            if(!ParseColor(value,out color))ParseColor(Preferences.DefaultColor,out color);
            SetColor(color,save,true);
        }

        // A gray or black selection has no intrinsic hue. Retain the last hue so the
        // user can drag back into the spectrum without the slider jumping to red.
        private void SetColor(Color color,bool save,bool updateText){
            int high=Math.Max(color.R,Math.Max(color.G,color.B));
            int low=Math.Min(color.R,Math.Min(color.G,color.B));
            brightness=high/255.0;
            saturation=high==0?0:(high-low)/(double)high;
            syncingColor=true;
            if(high!=low)hue.Value=System.Drawing.Color.FromArgb(color.R,color.G,color.B).GetHue();
            syncingColor=false;
            PaintColor(color,save,updateText);
        }

        private static double Clamp(double n){return Math.Min(1,Math.Max(0,n));}
        private void PickColor(Point p){
            if(colorField.ActualWidth<=0 || colorField.ActualHeight<=0)return;
            saturation=Clamp(p.X/colorField.ActualWidth);
            brightness=1-Clamp(p.Y/colorField.ActualHeight);
            ApplyPicker();
        }
        private void PositionMarker(){
            double x=saturation*colorField.ActualWidth,y=(1-brightness)*colorField.ActualHeight;
            Canvas.SetLeft(colorMarker,Math.Max(0,Math.Min(x-8,colorField.ActualWidth-16)));
            Canvas.SetTop(colorMarker,Math.Max(0,Math.Min(y-8,colorField.ActualHeight-16)));
        }
        private Color PureHue(){
            double h=hue.Value/60;
            byte up=(byte)Math.Round((h-Math.Floor(h))*255);
            byte down=(byte)(255-up);
            switch((int)h%6){
                case 0:return Color.FromRgb(255,up,0);
                case 1:return Color.FromRgb(down,255,0);
                case 2:return Color.FromRgb(0,255,up);
                case 3:return Color.FromRgb(0,down,255);
                case 4:return Color.FromRgb(up,0,255);
                default:return Color.FromRgb(255,0,down);
            }
        }
        private byte Channel(byte component){
            return (byte)Math.Round(brightness*(255+(component-255)*saturation));
        }
        private void ApplyPicker(){
            Color pure=PureHue();
            PaintColor(Color.FromRgb(Channel(pure.R),Channel(pure.G),Channel(pure.B)),true,true);
        }
        private void PaintColor(Color color,bool save,bool updateText){
            var brush=new SolidColorBrush(color);brush.Freeze();
            Get<Rectangle>("Shade").Fill=brush;
            Get<Border>("ColorPreview").Background=brush;
            Get<Rectangle>("PureHue").Fill=new SolidColorBrush(PureHue());
            PositionMarker();
            Prefs.BackgroundColor=String.Format("#{0:X2}{1:X2}{2:X2}",color.R,color.G,color.B);
            foreach(Button swatch in Get<Panel>("ColorPresets").Children)((Border)swatch.Content).BorderBrush=String.Equals((string)swatch.Tag,Prefs.BackgroundColor,StringComparison.OrdinalIgnoreCase)?Look("Accent"):Brushes.Transparent;
            if(updateText)SyncHex();
            else Get<Border>("HexBorder").ClearValue(Border.BorderBrushProperty);
            if(save)Changed();
        }
        private void SyncHex(){
            syncingColor=true;
            hex.Text=Prefs.BackgroundColor;
            Get<Border>("HexBorder").ClearValue(Border.BorderBrushProperty);
            syncingColor=false;
        }
    }
}
