using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;

public partial class Desk {
    static void InstallStudioSelect(ResourceDictionary resources){
        var styles=(ResourceDictionary)XamlReader.Parse(studioSelectStyles);
        resources[typeof(ComboBox)]=styles[typeof(ComboBox)];
        resources[typeof(ComboBoxItem)]=styles[typeof(ComboBoxItem)];
    }

    void CheckStudioSelect(){
        var values=new[]{"Ribbon","Columns","Ring"};
        var combo=new ComboBox{Width=215,ItemsSource=values,SelectedIndex=1};
        stage.Children.Add(combo);
        try{
        combo.Measure(new Size(230,40));combo.Arrange(new Rect(0,0,215,36));combo.ApplyTemplate();
        CheckStudio(combo.Template!=null,"App-wide implicit ComboBox style resolves in the real shell");
        var surface=combo.Template.FindName("SelectSurface",combo) as Border;
        var popup=combo.Template.FindName("PART_Popup",combo) as Popup;
        var optionText=combo.Template.FindName("SelectedContent",combo) as ContentPresenter;
        CheckStudio(surface!=null&&popup!=null&&popup.Child is Border&&optionText!=null&&
            Equals(optionText.Content,"Columns")&&ReferenceEquals(combo.ItemsSource,values),"Themed selector preserves the active string item and native popup");
        var drop=(Border)popup.Child;
        Func<Brush,Color,bool> hasTone=(brush,tone)=>brush is SolidColorBrush&&((SolidColorBrush)brush).Color==tone;
        CheckStudio(hasTone(surface.Background,StudioPanel.Color)&&hasTone(drop.Background,StudioPanel.Color),"Closed selector and dropdown both follow the current theme");
        string previous=p.Theme;
        try{
            p.Theme=previous=="Paper"?"Midnight":"Paper";ApplyAppPalette();
            CheckStudio(hasTone(surface.Background,StudioPanel.Color)&&hasTone(drop.Background,StudioPanel.Color)&&hasTone(combo.Foreground,StudioText.Color),"Live palette changes update selector, popup, and text");
        }finally{p.Theme=previous;ApplyAppPalette();}
        combo.IsEditable=true;combo.Text="Editable";
        var editor=combo.Template.FindName("PART_EditableTextBox",combo) as TextBox;
        CheckStudio(editor!=null&&editor.Visibility==Visibility.Visible&&editor.Text=="Editable",
            "Themed editable selector keeps its native text box");
        var tagged=new ComboBox();
        var taggedOption=new ComboBoxItem{Tag="ring",Content="Ring"};tagged.Items.Add(taggedOption);
        tagged.SelectedValuePath="Tag";tagged.SelectedValue="ring";
        taggedOption.Style=(Style)Application.Current.FindResource(typeof(ComboBoxItem));taggedOption.Measure(new Size(140,32));taggedOption.ApplyTemplate();
        CheckStudio(ReferenceEquals(tagged.SelectedItem,taggedOption)&&taggedOption.Template!=null&&taggedOption.Template.FindName("ItemSurface",taggedOption) is Border,
            "Themed option container keeps tag-based selection");
        }finally{stage.Children.Remove(combo);}
    }

    // Keep ComboBox and ComboBoxItem themselves: the stock selection, text search,
    // keyboard/automation peers, and collection properties still run under these templates.
    const string studioSelectStyles=@"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
    <Style TargetType='{x:Type ComboBoxItem}'>
        <Setter Property='Background' Value='Transparent'/>
        <Setter Property='Foreground' Value='{DynamicResource StudioText}'/>
        <Setter Property='HorizontalContentAlignment' Value='Stretch'/>
        <Setter Property='VerticalContentAlignment' Value='Center'/>
        <Setter Property='MinHeight' Value='30'/>
        <Setter Property='Padding' Value='9,4,8,4'/>
        <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='{x:Type ComboBoxItem}'>
                    <Border x:Name='ItemSurface' Background='{TemplateBinding Background}' CornerRadius='6' Padding='{TemplateBinding Padding}' SnapsToDevicePixels='True'>
                        <Grid>
                            <Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='17'/></Grid.ColumnDefinitions>
                            <ContentPresenter x:Name='ItemContent' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='{TemplateBinding VerticalContentAlignment}' RecognizesAccessKey='True' SnapsToDevicePixels='{TemplateBinding SnapsToDevicePixels}'/>
                            <Path x:Name='ItemCheck' Grid.Column='1' Width='11' Height='8' HorizontalAlignment='Center' VerticalAlignment='Center' Stretch='Uniform' Data='M 1,4 L 4,7 L 10,1' Stroke='{DynamicResource StudioAccent}' StrokeThickness='1.8' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' IsHitTestVisible='False' Opacity='0'/>
                        </Grid>
                    </Border>
                    <ControlTemplate.Triggers>
                        <Trigger Property='IsSelected' Value='True'>
                            <Setter TargetName='ItemSurface' Property='Background' Value='{DynamicResource StudioSelected}'/>
                            <Setter TargetName='ItemCheck' Property='Opacity' Value='1'/>
                        </Trigger>
                        <Trigger Property='IsHighlighted' Value='True'>
                            <Setter TargetName='ItemSurface' Property='Background' Value='{DynamicResource StudioEdge}'/>
                        </Trigger>
                        <Trigger Property='IsEnabled' Value='False'>
                            <Setter TargetName='ItemSurface' Property='Opacity' Value='.45'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>
    <Style TargetType='{x:Type ComboBox}'>
        <Setter Property='Background' Value='{DynamicResource StudioPanel}'/>
        <Setter Property='Foreground' Value='{DynamicResource StudioText}'/>
        <Setter Property='BorderBrush' Value='{DynamicResource StudioEdge}'/>
        <Setter Property='BorderThickness' Value='1'/>
        <Setter Property='Padding' Value='10,4,8,4'/>
        <Setter Property='MinHeight' Value='32'/>
        <Setter Property='MaxDropDownHeight' Value='280'/>
        <Setter Property='HorizontalContentAlignment' Value='Left'/>
        <Setter Property='VerticalContentAlignment' Value='Center'/>
        <Setter Property='FocusVisualStyle' Value='{x:Null}'/>
        <Setter Property='ScrollViewer.CanContentScroll' Value='True'/>
        <Setter Property='VirtualizingPanel.IsVirtualizing' Value='True'/>
        <Setter Property='VirtualizingPanel.VirtualizationMode' Value='Recycling'/>
        <Setter Property='ItemsPanel'><Setter.Value><ItemsPanelTemplate><VirtualizingStackPanel/></ItemsPanelTemplate></Setter.Value></Setter>
        <Setter Property='Template'>
            <Setter.Value>
                <ControlTemplate TargetType='{x:Type ComboBox}'>
                    <Grid x:Name='SelectRoot' SnapsToDevicePixels='True'>
                        <Grid.ColumnDefinitions><ColumnDefinition Width='*'/><ColumnDefinition Width='32'/></Grid.ColumnDefinitions>
                        <Border x:Name='SelectSurface' Grid.ColumnSpan='2' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='8' IsHitTestVisible='False'/>
                        <ToggleButton x:Name='SelectToggle' Grid.ColumnSpan='2' IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}' Focusable='False' IsTabStop='False' ClickMode='Press' Background='Transparent'>
                            <ToggleButton.Template>
                                <ControlTemplate TargetType='{x:Type ToggleButton}'>
                                    <Border Background='{TemplateBinding Background}' CornerRadius='8'/>
                                </ControlTemplate>
                            </ToggleButton.Template>
                        </ToggleButton>
                        <ContentPresenter x:Name='SelectedContent' Margin='{TemplateBinding Padding}' Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}' ContentStringFormat='{TemplateBinding SelectionBoxItemStringFormat}' ContentTemplateSelector='{TemplateBinding ItemTemplateSelector}' HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='{TemplateBinding VerticalContentAlignment}' SnapsToDevicePixels='{TemplateBinding SnapsToDevicePixels}' RecognizesAccessKey='True' ClipToBounds='True' IsHitTestVisible='False'/>
                        <TextBox x:Name='PART_EditableTextBox' Grid.Column='0' Margin='1' Padding='{TemplateBinding Padding}' Background='Transparent' Foreground='{TemplateBinding Foreground}' CaretBrush='{TemplateBinding Foreground}' BorderThickness='0' VerticalContentAlignment='{TemplateBinding VerticalContentAlignment}' FontFamily='{TemplateBinding FontFamily}' FontSize='{TemplateBinding FontSize}' FontWeight='{TemplateBinding FontWeight}' IsReadOnly='{TemplateBinding IsReadOnly}' Visibility='Collapsed'/>
                        <Path x:Name='SelectArrow' Grid.Column='1' Width='10' Height='6' HorizontalAlignment='Center' VerticalAlignment='Center' Stretch='Uniform' Data='M 1,1 L 5,5 L 9,1' Stroke='{TemplateBinding Foreground}' StrokeThickness='1.6' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' IsHitTestVisible='False'/>
                        <Popup x:Name='PART_Popup' Grid.ColumnSpan='2' AllowsTransparency='True' Placement='Bottom' VerticalOffset='4' PlacementTarget='{Binding RelativeSource={RelativeSource TemplatedParent}}' IsOpen='{TemplateBinding IsDropDownOpen}' Focusable='False'>
                            <Border x:Name='DropSurface' Background='{DynamicResource StudioPanel}' BorderBrush='{DynamicResource StudioEdge}' BorderThickness='1' CornerRadius='9' Padding='4' MinWidth='{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}' MaxHeight='{TemplateBinding MaxDropDownHeight}' SnapsToDevicePixels='True' KeyboardNavigation.DirectionalNavigation='Contained' KeyboardNavigation.TabNavigation='Cycle'>
                                <ScrollViewer x:Name='DropScroll' HorizontalScrollBarVisibility='Disabled' VerticalScrollBarVisibility='Auto' CanContentScroll='{TemplateBinding ScrollViewer.CanContentScroll}' PanningMode='VerticalOnly'>
                                    <ItemsPresenter x:Name='ItemsPresenter' SnapsToDevicePixels='{TemplateBinding SnapsToDevicePixels}'/>
                                </ScrollViewer>
                            </Border>
                        </Popup>
                    </Grid>
                    <ControlTemplate.Triggers>
                        <Trigger Property='IsMouseOver' Value='True'>
                            <Setter TargetName='SelectSurface' Property='BorderBrush' Value='{DynamicResource StudioText}'/>
                        </Trigger>
                        <Trigger Property='IsKeyboardFocusWithin' Value='True'>
                            <Setter TargetName='SelectSurface' Property='BorderBrush' Value='{DynamicResource StudioAccent}'/>
                        </Trigger>
                        <Trigger Property='IsDropDownOpen' Value='True'>
                            <Setter TargetName='SelectSurface' Property='BorderBrush' Value='{DynamicResource StudioAccent}'/>
                            <Setter TargetName='SelectArrow' Property='Stroke' Value='{DynamicResource StudioAccent}'/>
                        </Trigger>
                        <Trigger Property='IsEditable' Value='True'>
                            <Setter Property='IsTabStop' Value='False'/>
                            <Setter TargetName='SelectedContent' Property='Visibility' Value='Collapsed'/>
                            <Setter TargetName='PART_EditableTextBox' Property='Visibility' Value='Visible'/>
                            <Setter TargetName='SelectToggle' Property='Grid.Column' Value='1'/>
                            <Setter TargetName='SelectToggle' Property='Grid.ColumnSpan' Value='1'/>
                        </Trigger>
                        <Trigger Property='IsEnabled' Value='False'>
                            <Setter TargetName='SelectRoot' Property='Opacity' Value='.55'/>
                        </Trigger>
                    </ControlTemplate.Triggers>
                </ControlTemplate>
            </Setter.Value>
        </Setter>
    </Style>
</ResourceDictionary>";
}
