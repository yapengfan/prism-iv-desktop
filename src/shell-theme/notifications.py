"""Prism IV • Windows 11 Notification Center Styler 1.8.

Target references
https://github.com/ramensoftware/windows-11-notification-center-styling-guide#common-targets
https://github.com/ramensoftware/windhawk-mods/blob/main/mods/windows-11-notification-center-styler.wh.cpp

Win+A and Win+N remain Windows surfaces. Nothing launches, hooks input, reads
notifications or changes Windows' theme. This module only returns style data.
"""
import re


def quick_settings(scheme, add, paint):
    """Win+A only. The v1.8 built-in Command Center and OS26 themes document
    these presenters. Keep their geometry and let Windows supply hit testing,
    icon animation, keyboard focus, disabled states and flyout navigation.
    """
    from palettes import blend, gradient, WHITE
    dark, base = scheme.dark, scheme.base
    left, sky, right = scheme.sea, scheme.p['sky'], scheme.sun
    ink = scheme.p['dark'] if dark else WHITE
    pole = WHITE if dark else scheme.p['dark']

    def glaze(*stops, direction='0,0 0,1'):
        return gradient(*[(pos, f'#{alpha:02X}{tone}') for pos, tone, alpha in stops],
                        direction=direction)

    # The direct Border of L1Grid ends BEFORE the battery row, and on 25H2
    # a second copy can end at the page break. Paint the full-height parent
    # exactly once. Keep the footer and paginated panels optically open.
    paint['QuickGlass'] = glaze(
        (0, left, 45 if dark else 66), (.17, sky, 18 if dark else 30),
        (.48, base, 7), (.78, right, 12 if dark else 23),
        (.96, right, 26 if dark else 44), (1, WHITE, 47 if dark else 124),
        direction='0,0 1,1')
    add('Grid#L1Grid','Background:=$QuickGlass','CornerRadius=15',
        'BorderThickness=0','BorderBrush=Transparent')
    add('Grid#L1Grid > Border, Grid#L1Grid > Grid#FooterGrid, Grid#FooterGrid',
        'Background=Transparent','CornerRadius=0','BorderBrush=Transparent','BorderThickness=0')
    add('Grid#L1Grid > Grid, ControlCenter.PaginatedGridView > Grid, '
        'ContentControl#SlidersGroup, ContentControl#TogglesGroup',
        'BorderBrush=Transparent','BorderThickness=0')
    # Network, Bluetooth and audio share the secondary frame. Let Windows
    # retain its controls, password fields, pairing and connection state.
    paint['PrismDetail'] = glaze((0,WHITE,31 if dark else 89),
        (.06,left,11),(.42,base,18),(.91,right,10),(1,WHITE,24 if dark else 77))
    add('ControlCenter.FrameWithContentChanged#L2Frame, '
        'QuickActions.ControlCenter.FrameWithContentChanged#L2Frame',
        'CornerRadius=15', 'Background:=$PrismDetail')
    add('NetworkUX.View.SettingsListViewItem > Windows.UI.Xaml.Controls.Primitives.ListViewItemPresenter#Root',
        'CornerRadius=7','PointerOverBackground:=$PrismWash','PressedBackground:=$PrismPressed')
    # A smoked lens with a cool entrance and a warm exit. Keep the brightest
    # caustic on the perimeter so the centre can carry the native glyph.
    def key(lift, down=False):
        body=blend(base,pole,lift)
        a,b=(right,left) if down else (left,right)
        return glaze((0,blend(body,a,.08),222),(.24,body,204),
                     (.68,blend(body,base,.26),218),(1,blend(body,b,.10),230),
                     direction='0,0 1,1' if down else '0,.12 1,.88')
    paint['QuickKey']=key(.067 if dark else .042)
    paint['QuickHover']=key(.136 if dark else .09)
    paint['QuickDown']=key(.023 if dark else .145,True)
    def active(lift, down=False):
        def tint(c,amount):
            # Bright glass on smoked palettes, denser ink on day palettes.
            return blend(c,pole,amount if dark else amount+.26)
        return glaze((0,tint(left,lift+.08),255),
                     (.19,tint(left,lift),255),
                     (.53,tint(blend(sky,base,.29 if dark else .08),lift-.06),255),
                     (.82,tint(right,lift),255),
                     (1,tint(right,lift+.16),255),
                     direction='0,.7 1,.28' if down else '0,.43 1,.6')
    paint['QuickOn']=active(.395 if dark else .41)
    paint['QuickOnHover']=active(.47)
    paint['QuickOnDown']=active(.36 if dark else .39,True)
    paint['QuickInk'] = f'<SolidColorBrush Color="#FF{ink}"/>'
    edge_a,edge_b=scheme.left,scheme.right
    pearl=blend(sky,pole,.76)
    paint['QuickHair']=glaze((0,pearl,61),(.37,pearl,18),(.69,edge_b,25),
                             (1,pearl,64),direction='0,0 1,1')
    paint['QuickRim']=glaze((0,edge_a,234),(.14,pearl,210),(.43,edge_a,82),
                            (.7,edge_b,118),(.9,pearl,242),(1,edge_b,219),
                            direction='0,.14 1,.86')
    paint['QuickRimIn']=glaze((0,pearl,67),(.46,edge_a,91),(.78,edge_b,184),
                              (1,pearl,250),direction='0,0 1,1')
    from quick_switch import switches
    switches(add, paint)

    # Keep native AsyncSlider ownership, input and Automation. Only its
    # horizontal presentation changes, and only inside the quick action group.
    from quick_rail import rail
    add('ContentControl#SlidersGroup > * > ControlCenter.AsyncSlider',
        'Template:='+rail(scheme))
    tools = ('Button#VolumeL2Button','Button#FooterButton',
             'Button[AutomationProperties.AutomationId=Microsoft.QuickAction.Volume]',
             'Button[AutomationProperties.AutomationId=Microsoft.QuickAction.Battery]')
    add(', '.join(tools), 'CornerRadius=8')
    add(', '.join(t+' > ContentPresenter@CommonStates' for t in tools), 'CornerRadius=8',
        'Background@PointerOver:=$QuickHover', 'Background@Pressed:=$QuickDown')


def build(scheme):
    """Return one flat Windhawk settings mapping for a palettes.Scheme."""
    # Import lazily so palettes can register this builder during module load.
    from palettes import Surfaces, blend, gradient
    from compile import flat

    model = {'theme': '', 'controlStyles': []}
    layers = Surfaces(scheme, model)
    add, paint = layers.add, layers.brush
    night = scheme.dark
    base = scheme.base
    white = 'FFFFFF'
    shade = scheme.p['dark']
    cold, warm = scheme.sea, scheme.sun
    neutral = blend(base, white if night else shade, .065 if night else .056)
    # A raised button can sit on the brightest portion of the inner bevel.
    # Attenuate these two layers locally to protect small labels on pale glass.
    if night:
        for key, alpha in (('PrismSheet', .66), ('PrismPick', .72)):
            paint[key] = re.sub(r'Opacity="[^"]+"', f'Opacity="{alpha}"', paint[key], count=1)
    tint = .86 if night else .88
    paint['PrismCenter'] = (
        f'<WindhawkBlur BlurAmount="24" TintColor="#{base}" '
        f'TintOpacity="{tint}" TintSaturation="0.86" '
        f'NoiseOpacity="0.012" FallbackColor="#{base}"/>'
    )
    paint['PrismCard'] = gradient(
        (0, '#' + blend(neutral, cold, .075)),
        (.32, '#' + neutral), (.72, '#' + neutral),
        (1, '#' + blend(neutral, warm, .062)),
        direction='0,0 1,0.83', opacity=.85)
    # A short, bright specular line across the leading edge of the header.
    paint['PrismCrown'] = gradient(
        (0, '#'+('23' if night else '95')+white),
        (.16, '#'+('0F' if night else '55')+white),
        (1, '#00'+white), direction='0,0 0,1')

    # Each panel has one compositor blur. The remaining layers are inexpensive
    # brushes on existing controls, including the quick-settings second page.
    add('Grid#ControlCenterRegion, Grid#MediaTransportControlsRegion, '
        'Grid#NotificationCenterGrid, Grid#CalendarCenterGrid',
        scheme.request, 'Background:=$PrismCenter', 'CornerRadius=16',
        'BorderThickness=1', 'BorderBrush:=$PrismRim')
    add('Grid#MediaTransportControlsRoot',
        'Background:=$PrismSheet', 'CornerRadius=15',
        'BorderThickness=1', 'BorderBrush:=$PrismLip')
    quick_settings(scheme, add, paint)

    # Only the native toast plate. Content, accessibility, timing and dismissal
    # stay untouched, including elevated priority and interactive notifications.
    add('Border#ToastBackgroundBorder, Border#ToastBackgroundBorder2',
        scheme.request, 'Background:=$PrismCenter','CornerRadius=13',
        'BorderThickness=1','BorderBrush:=$PrismRim')
    add('Grid#NotificationCenterTopBanner',
        'Background:=$PrismCrown', 'CornerRadius=15,15,0,0',
        'BorderThickness=0,1,0,1', 'BorderBrush:=$PrismLip')
    add('Grid#NotificationCenterGrid > * > ActionCenter.FlexibleItemView',
        'CornerRadius=10')
    add('Grid#NotificationCenterGrid > * > Border#ItemOpaquePlating',
        'Background:=$PrismCard', 'CornerRadius=10',
        'BorderThickness=1', 'BorderBrush:=$PrismThread')
    add('Grid#NotificationCenterGrid > * > Button#DismissButton, '
        'Grid#NotificationCenterGrid > * > Button#SettingsButton, '
        'Windows.UI.Xaml.Controls.Primitives.ToggleButton#DoNotDisturbButton',
        'CornerRadius=8')

    # Preserve calendar selection, today, focus timer and the collapsed view.
    add('StackPanel#CalendarHeader', 'Background:=$PrismCrown',
        'CornerRadius=15,15,0,0', 'BorderThickness=0,1,0,0',
        'BorderBrush:=$PrismLip')
    add('Border#CalendarHeaderMinimizedOverlay',
        'Background:=$PrismSheet', 'CornerRadius=15', 'BorderThickness=1',
        'BorderBrush:=$PrismLip')
    add('ScrollViewer#CalendarControlScrollViewer', 'Background=Transparent')
    add('ScrollViewer#CalendarControlScrollViewer > Border#Root',
        'Background:=$PrismCard', 'CornerRadius=10', 'BorderThickness=1',
        'BorderBrush:=$PrismThread')
    add('Grid#FocusGrid', 'Background:=$PrismWell', 'CornerRadius=0,0,15,15',
        'BorderThickness=0,1,0,0', 'BorderBrush:=$PrismThread')
    buttons = ('Button#ClearAll', 'Button#ExpandCollapseButton')
    add(', '.join(buttons) + ', CalendarView#CalendarControl > Border > Grid > Grid > Button',
        'CornerRadius=8')
    add(', '.join(b+' > ContentPresenter#ContentPresenter@CommonStates' for b in buttons),
        'CornerRadius=8', 'Background@PointerOver:=$PrismPick',
        'BorderBrush@PointerOver:=$PrismThread', 'Background@Pressed:=$PrismPressed')

    referenced = {name for item in model['controlStyles'] for row in item['styles']
                  for name in re.findall(r'\$(\w+)', row)}
    model['styleConstants'] = [k+'='+v for k,v in paint.items() if k in referenced]
    assert referenced <= paint.keys()
    return flat(model)
