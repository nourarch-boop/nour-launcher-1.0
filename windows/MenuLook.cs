using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace NourLauncher {
    // The right-click menus of the launcher and the dock.
    internal static partial class NourLook {
        private static ResourceDictionary menus;
        internal static ContextMenu RightClick(){
            if(menus==null)menus=(ResourceDictionary)XamlReader.Parse(MenuXaml);
            var menu=new ContextMenu{Style=(Style)menus["Menu"],FontFamily=Sans};
            menu.Resources.Add(typeof(MenuItem),menus["Item"]);
            menu.Resources.Add(MenuItem.SeparatorStyleKey,menus["Line"]);
            return menu;
        }
        private const string MenuXaml=@"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
 <Style x:Key='Menu' TargetType='ContextMenu'>
  <Setter Property='FontSize' Value='13'/><Setter Property='Foreground' Value='#E1E1E1'/><Setter Property='HasDropShadow' Value='False'/><Setter Property='Grid.IsSharedSizeScope' Value='True'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ContextMenu'>
   <Border Margin='14,6,14,20' Background='#323232' BorderBrush='#474747' BorderThickness='1' CornerRadius='12' Padding='5' SnapsToDevicePixels='True'>
    <Border.Effect><DropShadowEffect BlurRadius='18' ShadowDepth='3' Direction='270' Opacity='.4'/></Border.Effect>
    <ItemsPresenter/>
   </Border>
  </ControlTemplate></Setter.Value></Setter>
 </Style>
 <Style x:Key='Item' TargetType='MenuItem'>
  <Setter Property='Foreground' Value='#E1E1E1'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='MenuItem'>
   <Border x:Name='Face' Background='Transparent' CornerRadius='7' Padding='12,7'>
    <DockPanel>
     <Path x:Name='Tick' DockPanel.Dock='Right' Visibility='Collapsed' Margin='18,0,0,0' VerticalAlignment='Center' Data='M0,4.5 L3.5,8 L10,1' Stroke='#E1E1E1' StrokeThickness='1.8' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round'/>
     <ContentPresenter ContentSource='Header' RecognizesAccessKey='False' VerticalAlignment='Center' Margin='0,0,14,0'/>
    </DockPanel>
   </Border>
   <ControlTemplate.Triggers>
    <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='Face' Property='Background' Value='#474747'/></Trigger>
    <Trigger Property='IsChecked' Value='True'><Setter TargetName='Tick' Property='Visibility' Value='Visible'/></Trigger>
    <Trigger Property='IsEnabled' Value='False'><Setter Property='Foreground' Value='#7C7C7C'/></Trigger>
   </ControlTemplate.Triggers>
  </ControlTemplate></Setter.Value></Setter>
 </Style>
 <Style x:Key='Line' TargetType='Separator'>
  <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Separator'><Border Height='1' Margin='10,5' Background='#474747'/></ControlTemplate></Setter.Value></Setter>
 </Style>
</ResourceDictionary>";
    }
}
