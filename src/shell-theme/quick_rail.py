"""One reversible, native horizontal Slider template for the Win+A level controls."""
from palettes import WHITE, blend, gradient


def rail(theme, compact=False):
    """Keep the outer AsyncSlider, its value, accessible provider and native Thumb.
    The three columns and named parts match the horizontal system template.
    All optics are vector geometry. No bitmaps, paths to files or frame timer.
    """
    dark = theme.dark
    left, right, sky = theme.left, theme.right, theme.p['sky']
    bg, paper = theme.base, WHITE if dark else theme.p['dark']
    ice, gold = blend(left,paper,.46), blend(right,paper,.60)
    def brush(*colors, axis='0,.5 1,.5'):
        return gradient(*[(a,f'#{alpha:02X}{color}') for a,color,alpha in colors], direction=axis)
    def tag(prop, value):
        return f'<{prop}>{value}</{prop}>'
    def stroke(d, w, tint, opacity):
        return (f'<Path Data="{d}" StrokeThickness="{w}" Opacity="{opacity}" '
                'StrokeStartLineCap="Round" StrokeEndLineCap="Round">'
                + tag('Path.Stroke',tint) + '</Path>')
    # Keep the centre dark enough for a pale thumb, even on pearl themes.
    glass=brush((0,blend(bg,left,.17),255),(.42,blend(bg,left,.046),245),
                (.65,blend(bg,right,.045),244),(1,blend(bg,right,.168),255))
    rim=brush((0,left,174),(.3,ice,92),(.53,paper,37),(.85,right,114),(1,gold,227),
              axis='0,.18 1,.87')
    veil=brush((0,WHITE,28 if dark else 153),(.2,WHITE,3),(.48,bg,0),
               (.86,sky,19),(1,WHITE,56 if dark else 163),axis='0,0 0,1')
    # Two independently curved filaments fade through the middle. The outer
    # diffuse passes avoid a hard straight line across the middle of the rail.
    wave=brush((0,left,232),(.21,ice,206),(.55,sky,49),(.79,right,215),(1,gold,255))
    line=brush((0,ice,250),(.24,ice,198),(.52,sky,44),(.85,gold,224),(1,paper,251))
    d='M0,24 C54,13 98,34 148,28 S210,23 244,16'
    e='M0,28 C54,34 107,16 165,23 S220,29 244,25'
    # Move each optical layer independently below the thumb. The overscan
    # covers the whole well through the turn, without updating a Path or
    # binding any animation to the slider value or its three layout columns.
    def layer(name, paths):
        return (f'<Canvas Width="244" Height="32"><Canvas.RenderTransform>'
                f'<CompositeTransform x:Name="{name}" CenterX="122" CenterY="24" ScaleX="1.3"/>'
                f'</Canvas.RenderTransform>{paths}</Canvas>')
    def glide(name,prop,a,b,t):
        return (f'<DoubleAnimation Storyboard.TargetName="{name}" Storyboard.TargetProperty="{prop}" '
                f'From="{a}" To="{b}" Duration="0:0:{t}" AutoReverse="True" RepeatBehavior="1x">'
                '<DoubleAnimation.EasingFunction><SineEase EasingMode="EaseInOut"/>'
                '</DoubleAnimation.EasingFunction></DoubleAnimation>')
    motion=('<Grid.Triggers><EventTrigger RoutedEvent="FrameworkElement.Loaded"><BeginStoryboard><Storyboard>'
            +glide('Current','TranslateX',-32,31,3.74)+glide('Current','SkewY',-1.7,1.16,2.82)
            +glide('Undertone','TranslateX',32,-30,4.43)+glide('Undertone','TranslateY',1.2,-2.1,2.35)
            +'</Storyboard></BeginStoryboard></EventTrigger></Grid.Triggers>')
    beams=layer('Current',''.join(stroke(d,w,wave,a) for w,a in [(13,.098),(8,.14),(4,.24),(2,.35)])
                +stroke(d,.94,line,.98))
    beams+=layer('Undertone',stroke(e,4,wave,.16)+stroke(e,.8,line,.62))
    ball=brush((0,blend(bg,left,.59),255),(.19,blend(left,bg,.21),255),
               (.47,blend(sky,bg,.54),255),(.79,blend(right,bg,.16),255),
               (1,gold,255),axis='0,.48 1,.53')
    ring=brush((0,ice,255),(.28,paper,246),(.56,sky,145),(.84,gold,255),
               (1,paper,255),axis='0,.21 1,.8')
    glint=brush((0,WHITE,154),(.28,WHITE,20),(.57,WHITE,0),
                (.92,WHITE,57),(1,WHITE,134),axis='.4,0 .54,1')
    # Windows drives the visual states. The glow eases up only while pointing
    # or dragging. The thumb remains centred on the actual system value.
    states=('<VisualStateManager.VisualStateGroups><VisualStateGroup x:Name="CommonStates">'
        '<VisualStateGroup.Transitions><VisualTransition GeneratedDuration="0:0:0.13"/>'
        '</VisualStateGroup.Transitions><VisualState x:Name="Normal"/>')
    for name,alpha in [('PointerOver',.9),('Pressed',1),('Disabled',.18)]:
        target='SliderContainer' if name=='Disabled' else 'Light'
        reaction='' if compact or name=='Disabled' else glide('GlintShift','TranslateX',0,(-21 if name=='Pressed' else 21),1.6)
        states+=('<VisualState x:Name="'+name+'"><Storyboard>'+reaction+
                 f'<DoubleAnimation Storyboard.TargetName="{target}" Storyboard.TargetProperty="Opacity" To="{alpha}" Duration="0"/>'
                 '</Storyboard></VisualState>')
    states+='</VisualStateGroup></VisualStateManager.VisualStateGroups>'
    # A single complete movement when the control is loaded. When the
    # system caches the panel offscreen there is no perpetual animation.
    if compact: motion=''
    else:
        beams=('<Canvas Width="244" Height="32"><Canvas.RenderTransform>'
            '<CompositeTransform x:Name="GlintShift" CenterX="122" ScaleX="1.2"/>'
            '</Canvas.RenderTransform>'+beams+'</Canvas>')
    template=''.join((
        '<ControlTemplate TargetType="Slider"><Grid Background="Transparent">',states,motion,
        '<Grid x:Name="SliderContainer" Background="Transparent" Control.IsTemplateFocusTarget="True">',
        '<Grid x:Name="HorizontalTemplate" Height="34" VerticalAlignment="Center">',
        '<Grid.ColumnDefinitions><ColumnDefinition Width="Auto"/><ColumnDefinition Width="Auto"/>',
        '<ColumnDefinition Width="*"/></Grid.ColumnDefinitions>',
        '<Grid Grid.ColumnSpan="3" CornerRadius="17" BorderThickness="1" IsHitTestVisible="False">',
        tag('Grid.Background',glass), tag('Grid.BorderBrush',rim),
        '<Rectangle>',tag('Rectangle.Fill',veil),'</Rectangle>',
        '<Viewbox x:Name="Light" Stretch="Fill" Opacity=".79"><Canvas Width="244" Height="32">',
        '<Canvas.Clip><RectangleGeometry Rect="0,0,244,32"/></Canvas.Clip>',
        beams,'</Canvas></Viewbox></Grid>',
        '<Rectangle x:Name="HorizontalTrackRect" Fill="Transparent" Grid.ColumnSpan="3"/>',
        '<Rectangle x:Name="HorizontalDecreaseRect" Fill="Transparent"/>',
        '<Thumb x:Name="HorizontalThumb" Grid.Column="1" Width="32" Height="32" ',
        'DataContext="{TemplateBinding Value}" AutomationProperties.AccessibilityView="Raw">',
        '<Thumb.Template><ControlTemplate TargetType="Thumb">',
        '<Grid Background="Transparent" Padding="3"><Ellipse StrokeThickness="1.1">',
        tag('Ellipse.Fill',ball),tag('Ellipse.Stroke',ring),'</Ellipse>',
        '<Ellipse Margin="1">',tag('Ellipse.Fill',glint),'</Ellipse></Grid>',
        '</ControlTemplate></Thumb.Template></Thumb></Grid></Grid></Grid></ControlTemplate>'))
    if compact:
        template=template.replace('Height="34"','Height="24"').replace('CornerRadius="17"','CornerRadius="12"')
        template=template.replace('Grid.Column="1" Width="32" Height="32"','Grid.Column="1" Width="22" Height="22"')
        template=template.replace('Padding="3"','Padding="2"')
    return template
