"""Build the offline shell profiles. Run with python -B palettes.py.
Inputs remain untouched. The only artifact is profiles.json next to this script.
"""
import json
import re
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

sys.dont_write_bytecode = True
import yaml
import compile as common

ROOT = Path(__file__).resolve().parent
WHITE = 'FFFFFF'
BLACK = '000000'
TEXT_DARK = 'F5F6FB'
TEXT_LIGHT = '161B24'


def read(path):
    return path.read_text('utf-8-sig')


def rgb(c):
    return tuple(bytes.fromhex(c))


def blend(a, b, t):
    # Same sRGB interpolation and truncation as Theme.Blend in native/Theme.cs.
    return bytes(int(x + (y-x)*t) for x,y in zip(rgb(a),rgb(b))).hex().upper()


def palettes():
    src = read(ROOT.parent / 'native' / 'Art.cs').split('Palettes={',1)[1].split('};',1)[0]
    rows = [json.loads('['+r+']') for r in re.findall(r'new\[\]\{(.*?)\}',src)]
    assert len(rows)==15 and len({r[0] for r in rows})==15
    for i, (name, _, mode, colors, rays) in enumerate(rows):
        assert mode in ('night','day')
        c, f = colors.upper().split(), rays.upper().split()
        assert len(c)==len(f)==4 and all(len(rgb(h))==3 for h in c+f)
        # Theme.Sea, Sky, Sun and Tint for the film and opal collections.
        sea, sky, sun, tint = f if i<5 else (
            blend(c[2],f[1],.50),blend(f[1],c[1],.36),
            blend(c[1],f[2],.55),blend(f[2],WHITE,.60))
        yield dict(i=i, name=name, dark=c[3], light=c[0],
                   sea=sea, sky=sky, sun=sun, tint=tint)


class Scheme:
    def __init__(self, palette, dark):
        self.p = p = palette
        self.dark = dark
        self.request = 'RequestedTheme=' + ('2' if dark else '1')
        self.base = p['dark' if dark else 'light']
        self.text = TEXT_DARK if dark else TEXT_LIGHT
        self.sea, self.sun = p['sea'], p['sun']
        # Colored rims need more depth on paper than on smoked glass.
        self.left = self.sea if dark else blend(self.sea,p['dark'],.34)
        self.right = self.sun if dark else blend(self.sun,p['dark'],.32)
        self.mid = WHITE if dark else blend(p['sky'],p['dark'],.65)

    def paint(self, original, role=''):
        p = self.p
        is_edge = role in ('PrismRim','PrismEdge','PrismHairline') or original.startswith('BorderBrush')
        marker = role=='PrismLight'
        sea, sun = (self.left,self.right) if is_edge else (self.sea,self.sun)
        swatches = {
            '0A1114': self.base, '59E7E2': sea, 'FFC383': sun,
            '88E4EC': p['sky'], 'FFF7E2': p['tint'],
            'BDEDED': blend(p['sky'],WHITE,.40),
            'ECF7FA': blend(p['sky'],WHITE,.78) if self.dark else self.mid,
            'F5F6FB': self.text, 'FFFFFF': self.mid if is_edge else WHITE,
            'A7C7CC': blend(sea,self.mid,.52), 'D4C8B7': blend(sun,self.mid,.52),
            'F1F5F6': self.mid, 'C6D6D9': blend(sea,self.mid,.71),
        }

        def color(match):
            alpha, code = match.groups()
            result = swatches[code]
            if marker:
                # Keep the active running indicator distinct from its own button.
                result = blend(result, WHITE if self.dark else p['dark'],.19 if self.dark else .62)
            elif not self.dark and role in ('PrismHover','PrismPress','PrismActive','PrismActiveHover'):
                result = blend(result,p['dark'],.20)
            return '#'+(alpha or '')+result
        return re.sub(r'#([0-9A-F]{2})?([0-9A-F]{6})(?![0-9A-F])',color,original)

    def resources(self, kind):
        # Each requested mode contains BOTH sets. If the host explicitly keeps
        # a different theme on a child, the paint follows its own text palette.
        bg = self.base
        d = self.dark
        if kind=='settings':
            return {
                'PrismGlass': bg,
                'PrismBase': blend(bg,'728B97' if d else WHITE,.086 if d else .42),
                'PrismPane': blend(bg,self.sea,.027 if d else .036),
            }
        backdrop = blend(bg,'778793' if d else WHITE,.28 if d else .65)
        return {'PrismExplorer'+k:v for k,v in {
            'Base': bg,
            'SeaShadow': blend(bg,self.sea,.114 if d else .085),
            'SunShadow': blend(bg,self.sun,.093 if d else .085),
            'SelectedStart': blend(backdrop,self.sea,.25 if d else .26),
            'SelectedCenter': blend(backdrop,WHITE if d else self.p['sky'],.115 if d else .23),
            'SelectedEnd': blend(backdrop,self.sun,.27),
            'Inset': '36'+blend(self.sea,WHITE,.45) if d else '83FFFFFF',
            'Hover': '1B'+blend(self.sea,WHITE,.69) if d else '18'+self.left,
            'Press': '30'+self.sea if d else '26'+self.left,
        }.items()}

    def classic_menu(self, raw):
        raw.update({
            'materialsAndTint.theme': 'dark' if self.dark else 'light',
            'materialsAndTint.matchMenuForeground': 1,
            'materialsAndTint.tintOpacity': 80 if self.dark else 85,
            'materialsAndTint.lightTint': '#'+self.p['light'],
            'materialsAndTint.darkTint': '#'+self.p['dark'],
            'hoverHighlight.highlightColor': '#'+self.left,
            'hoverHighlight.highlightRadius': 6,
            'hoverHighlight.highlightInset': 2,
            'hoverHighlight.highlightOpacity': 22 if self.dark else 17,
            'borderColor': '#'+blend(self.base,self.right,.28 if self.dark else .32),
            'tooltipPaddingX': 5,
            'tooltipPaddingY': 3,
        })
        return raw

    def transform(self, kind, src):
        if kind=='context':
            return self.classic_menu(dict(src))
        obj = common.nest(src)
        # A full-window transient acrylic turns solid medium gray when Explorer
        # loses focus. Keep the XAML prism surfaces over a stable Mica backdrop.
        if kind == "explorer":
            obj["backgroundTranslucentEffect"] = "mica"
        resource_map = {}
        if kind in ('explorer','settings'):
            for mode in ('Dark','Light'):
                values = Scheme(self.p,mode=='Dark').resources(kind)
                resource_map.update((k+'@'+mode,'#'+v) for k,v in values.items())
            # Host backdrop transparency is scoped to Settings. Keep its built-in
            # resources paired as in the official Translucent Settings11 theme.
            for row in obj['themeResourceVariables']:
                key,value = row.split('=',1)
                if key.startswith('Prism'):
                    assert key in resource_map
                else:
                    assert kind=='settings' and value=='#00000000'
                    for suffix in ('@Dark','@Light'):
                        resource_map[key.split('@')[0]+suffix] = value
            obj['themeResourceVariables'] = [k+'='+v for k,v in resource_map.items()]

        def brush(row):
            name, markup = row.split('=',1)
            markup = self.paint(markup,name)
            if name in ('PrismTitle','PrismFrame','PrismWork'):
                # Frame islands may sit above a Win32 surface in the opposite
                # theme. Keep enough local density for inherited XAML text.
                markup = re.sub(r'Opacity="[^"]+"','Opacity="0.84"',markup)
            if name in ('PrismBar','PrismFlyout','PrismMenu') and '<WindhawkBlur ' in markup:
                density = ('0.85' if self.dark else '0.88') if name=='PrismBar' else '0.84'
                markup = re.sub(r'TintOpacity="[^"]+"','TintOpacity="'+density+'"',markup)
            return name+'='+markup

        if 'styleConstants' in obj:
            obj['styleConstants'] = [brush(row) for row in obj['styleConstants']]

        # Named roots only. Preserve Windows' disabled, focus, contrast and link
        # semantics. Never assign a foreground to all text blocks or icons.
        islands = {
            'explorer': {
                'Grid#TabContainerGrid', 'Grid#NavigationBarControlGrid',
                'FileExplorerExtensions.CommandBarControl_Wave1 > Grid, Grid#CommandBarControlRootGrid',
                'Grid#HomeViewRootGrid, Grid#DetailsViewControlRootGrid',
                'FileExplorerExtensions.GalleryViewControl#GalleryViewControl > Grid',
            },
            'settings': {
                'SystemSettings.View.RootPage > Grid#RootPageGrid', 'Grid#TitleBar', 'Grid#PaneRoot',
                'SplitView#RootSplitView > Grid > Grid#ContentRoot > Border > Grid#ContentGrid',
            },
        }
        rules = obj['controlStyles']
        matched = set()
        for item in rules:
            target=item['target']
            rows = []
            if target in islands.get(kind,set()):
                matched.add(target)
                rows.append(self.request)
            for original in item['styles']:
                row=self.request if original.startswith('RequestedTheme=') else self.paint(original)
                if kind=='settings':
                    if '<AcrylicBrush ' in row:
                        tint='0.84' if target=='Grid#PaneRoot' else '0.76'
                        row = re.sub(r'TintOpacity="[^"]+"','TintOpacity="'+tint+'"',row)
                    if target.endswith('Grid#RootPageGrid'):
                        row = row.replace('Opacity="0.16"','Opacity="0.59"')
                rows.append(row)
            if target in ('TextBox#CommandSearchTextBox',
                          'AutoSuggestBox#PART_AutoSuggestBox > Grid#LayoutRoot > TextBox#TextBox, AutoSuggestBox#FileExplorerSearchBox > Grid#LayoutRoot > TextBox#TextBox'):
                rows.append('Foreground:=<SolidColorBrush Color="{ThemeResource TextFillColorPrimary}"/>')
            item['styles']=rows
        assert matched==islands.get(kind,set())
        # Flyouts are detached from their owners and do not inherit that root.
        if kind=='explorer':
            rules.append(dict(target='MenuFlyoutPresenter, CommandBarOverflowPresenter#SecondaryItemsControl, Microsoft.UI.Xaml.Controls.Primitives.CommandBarFlyoutCommandBar', styles=[self.request]))
        if kind=='settings':
            rules.append(dict(target='Windows.UI.Xaml.Controls.MenuFlyoutPresenter',styles=[self.request]))
        Surfaces(self,obj).apply(kind)
        return common.flat(obj)


def gradient(*points, direction='0,0.5 1,0.5', opacity=1):
    start,end=direction.split()
    stops=''.join(f'<GradientStop Offset="{at}" Color="{value}"/>' for at,value in points)
    return (f'<LinearGradientBrush StartPoint="{start}" EndPoint="{end}" '
            f'Opacity="{opacity}">{stops}</LinearGradientBrush>')


class Surfaces:
    """Named native surfaces. Only touch named artwork and layout roots.
    The module guides and the built-in themes define these XAML paths. Use
    existing template layers for the highlight, bevel, and inset respectively.
    """
    def __init__(self, scheme, obj):
        self.scheme=scheme
        self.rules=obj['controlStyles']
        self.brush=dict(c.split('=',1) for c in obj.get('styleConstants',[]))
        self.obj=obj
        self.make_materials()

    def change(self, prefix, *settings):
        # A named root can also be the prefix of its child selectors.
        group,=([item for item in self.rules if item['target']==prefix] or
                [item for item in self.rules if item['target'].startswith(prefix)])
        merged={}
        for rule in group['styles']+list(settings):
            merged[rule.split('=',1)[0].rstrip(':')]=rule
        group['styles']=list(merged.values())

    def add(self, target, *settings):
        assert not any(s['target']==target for s in self.rules)
        self.rules.append({'target':target,'styles':list(settings)})

    def make_materials(self):
        p=self.scheme
        d=p.dark
        sea, sun, neutral = p.left,p.right,p.mid
        sky = p.p['sky'] if d else blend(p.p['sky'],p.p['dark'],.34)
        top, bottom = blend(sea,WHITE,.51),blend(sun,WHITE,.48)
        def color(c, a):
            return '#'+format(a,'02X')+c
        # Distinct glints at the two ends fade into a low-contrast middle.
        b=self.brush
        b['PrismRim']=gradient((0,color(sea,192)),(.09,color(sky,128)),
            (.19,color(top,161 if d else 216)),(.36,color(neutral,62)),
            (.55,color(neutral,34)),(.74,color(bottom,132 if d else 203)),
            (.88,color(sun,116)),(1,color(sun,197)),direction='0,0.37 1,0.63')
        b['PrismThread']=gradient((0,color(sea,87)),(.22,color(neutral,41)),
            (.59,color(neutral,24)),(.82,color(bottom,69)),(1,color(sun,90)))
        # Vertical light and shade across a 1 DIP stroke. No shadow effects
        # or shader plug-ins are attached to a frame, control or child.
        b['PrismLip']=gradient((0,color(WHITE,132 if d else 244)),
            (.21,color(top,42)),(.55,color(neutral,18)),(.87,color(BLACK,56)),
            (1,color(bottom,114 if d else 152)),direction='0,0 0,1')
        b['PrismWell']=gradient((0,color(BLACK,105 if d else 37)),
            (.09,color(BLACK,54 if d else 12)),(.36,color(BLACK,35 if d else 6)),
            (.87,color(WHITE,7 if d else 69)),(1,color(WHITE,25 if d else 161)),
            direction='0,0 0,1')
        b['PrismPaneEdge']=gradient((0,color(sea,141)),(.32,color(neutral,35)),
            (.79,color(neutral,24)),(1,color(sun,113)),direction='0,0 0,1')
        b['PrismSheet']=gradient((0,color(WHITE,47 if d else 199)),
            (.065,color(WHITE,19 if d else 118)),(.6,color(WHITE,11 if d else 81)),
            (.94,color(neutral,6 if d else 10)),(1,color(BLACK,34 if d else 17)),
            direction='0,0 0,1')
        # Avoid buying a blur surface for every repeated menu or app item.
        b['PrismWash']=gradient((0,color(sea,45)),(.35,color(top,25 if d else 91)),
            (.67,color(neutral,20)),(1,color(sun,39)),direction='0,0.15 1,0.85')
        b['PrismPick']=gradient((0,color(sea,74)),(.34,color(sky,43)),
            (.68,color(neutral,29)),(1,color(sun,62)),direction='0,0.32 1,0.68')
        b['PrismPressed']=gradient((0,color(BLACK,87 if d else 45)),
            (.16,color(BLACK,43 if d else 27)),(.68,color(sea,29)),
            (1,color(bottom,45)),direction='0,0 0,1')

    def quiet(self):
        # Reserve the split-colour specular edge for the outside of a surface.
        # Repeated rows use a single low-opacity paint, never a highlight band.
        p=self.scheme
        def solid(color,alpha):
            return f'<SolidColorBrush Color="#{alpha:02X}{color}"/>'
        b=self.brush
        b['PrismRim']=gradient((0,'#69'+p.left),(.28,'#30'+p.mid),
                               (.63,'#23'+p.mid),(1,'#60'+p.right),
                               direction='0,0.37 1,0.63')
        neutral=WHITE if p.dark else p.p['dark']
        b['PrismSheet']=solid(WHITE,12 if p.dark else 93)
        b['PrismWell']=solid(neutral,18 if p.dark else 13)
        b['PrismWash']=solid(neutral,24 if p.dark else 18)
        b['PrismPressed']=solid(neutral,34 if p.dark else 29)
        b['PrismPick']=solid(blend(p.left,neutral,.31),43 if p.dark else 38)

    def settings(self):
        # Keep only the outer shell edge. The pane and the content extend
        # behind the search box on 24H2, so neither can draw a vertical seam.
        self.change('SystemSettings.View.RootPage > Grid#RootPageGrid',
                    'BorderThickness=1','BorderBrush:=$PrismRim','CornerRadius=8')
        for prefix in ('Grid#PaneRoot','SplitView#RootSplitView'):
            self.change(prefix,'BorderThickness=0','BorderBrush=Transparent','CornerRadius=0')
        self.change('Grid#TitleBar','Background=Transparent')
        self.change('StackPanel#SettingsCommandSearchBoxBackground','Background=Transparent')
        # Use the native text field, expander and list templates. Their focus,
        # disabled, pointer and pressed visuals remain under Windows control.
        self.change('SystemSettings.View.SpacingStackPanel > ContentPresenter > SystemSettings.View.EntityItem >',
                    'Background:=$PrismSheet','CornerRadius=8')
        self.change('Windows.UI.Xaml.Controls.MenuFlyoutPresenter >',
                    'BorderBrush:=$PrismRim','Padding=4')
        self.add('SystemSettings.View.SettingsNavigationViewItem > Grid#NVIRootGrid > '
                 'Microsoft.UI.Xaml.Controls.Primitives.NavigationViewItemPresenter#NavigationViewItemPresenter > '
                 'Grid#LayoutRoot@PointerStates',
                 'CornerRadius=8','Margin=8,1,8,1',
                 'Background@Selected:=$PrismPick','Background@PointerOver:=$PrismWash',
                 'Background@PointerOverSelected:=$PrismPick','Background@Pressed:=$PrismPressed',
                 'Background@PressedSelected:=$PrismPressed')

    def explorer(self):
        # XAML islands over the native frame. Keep address bar margins small
        # because the Win32 frame has a fixed allocation for the navigation bar.
        b=self.brush
        resource=lambda key: '{ThemeResource PrismExplorer'+key+'}'
        base,cold,warm=map(resource,['Base','SeaShadow','SunShadow'])
        # Each native row has its own coordinate space. The same horizontal
        # ramp on all three roots avoids a bright band at every row boundary.
        b['PrismFrame']=gradient((0,cold),(.36,base),(.65,base),(1,warm),
                                  direction='0,0.5 1,0.5',opacity=.84)
        self.change('Grid#TabContainerGrid','Background:=$PrismFrame')
        # Clear only the paint. Keep the tab strip's native layout and hitboxes.
        self.add('Grid#TabContainerGrid > Border#LeftBottomBorderLine, '
                 'Grid#TabContainerGrid > Border#RightBottomBorderLine',
                 'Background=Transparent','BorderBrush=Transparent','BorderThickness=0')
        center=resource('SelectedCenter')
        b['PrismActiveTab']=gradient((0,resource('SelectedStart')),(.42,center),
            (.6,center),(1,resource('SelectedEnd')),direction='0,0.34 1,0.66',opacity=.94)
        self.change('TabViewItem > Grid#LayoutRoot > Canvas','Stroke=Transparent','StrokeThickness=0')
        self.change('TabViewItem > Grid#LayoutRoot@CommonStates','Margin=2,1,2,1',
                    'Background@PointerOver:=$PrismWash','Background@Pressed:=$PrismPressed')
        self.change('Grid#NavigationBarControlGrid','BorderThickness=0')
        self.change('FileExplorerExtensions.AddressBarControl','Background:=$PrismWell',
                    'BorderBrush=Transparent','BorderThickness=0')
        self.change('AutoSuggestBox#FileExplorerSearchBox >','Background@Normal:=$PrismWell',
                    'Background@PointerOver:=$PrismWash','BorderBrush@Normal=Transparent',
                    'BorderBrush@PointerOver=Transparent')
        self.change('FileExplorerExtensions.CommandBarControl_Wave1','BorderThickness=0','BorderBrush=Transparent')
        self.change('AppBarButton > Grid#Root@CommonStates','Background@PointerOver:=$PrismWash',
                    'Background@Pressed:=$PrismPressed')
        # Explorer does not supply a translucent backdrop behind its modern
        # context menu. Use solid stops, never an exposed transparent region.
        b['PrismMenu']=gradient((0,cold),(.12,base),(.61,base),(1,warm),
                                 direction='0,0 0.84,1')
        for prefix in ('CommandBarOverflowPresenter#SecondaryItemsControl >','MenuFlyoutPresenter > Border'):
            self.change(prefix,'BorderBrush:=$PrismRim','Padding=4','CornerRadius=12')
        self.change('Grid#OuterOverflowContentRootV2','CornerRadius=12')
        self.change('Microsoft.UI.Xaml.Controls.Primitives.CommandBarFlyoutCommandBar >',
                    'Background:=$PrismMenu','BorderBrush=Transparent','BorderThickness=0','CornerRadius=12')
        self.add('CommandBarOverflowPresenter#SecondaryItemsControl > Microsoft.UI.Xaml.Controls.AppBarButton',
                 'CornerRadius=7','Margin=2,1,2,1')

    def start(self):
        # Main and companion panels each have a backdrop and an inset overlay.
        # Clear the latter. Do not paint a second plate under their contents.
        self.change('Border#AcrylicOverlay','Background=Transparent',
                    'BorderBrush=Transparent','BorderThickness=0')
        for item in self.rules:
            if item['target'].startswith(('StartMenu.SearchBoxToggleButton','Border#ContentBorder@')):
                item['styles']=['CornerRadius=8','Background@PointerOver:=$PrismWash',
                                'Background@Pressed:=$PrismPressed']
                if item['target'].startswith('StartMenu.Search'):
                    item['styles']+=['Background:=$PrismWell','Background@Checked:=$PrismPick']
        # Pinned, recommended and category layouts keep their native bounds
        # and scroll behaviour. Paint feedback only when an item is active.
        self.add('StartDocked.AllAppsGridListViewItem > Grid@CommonStates > Border#BackgroundBorder',
                 'CornerRadius=8','Background@PointerOver:=$PrismWash',
                 'Background@Pressed:=$PrismPressed','Background@Selected:=$PrismPick')
        self.add('StartMenu.ExpandedFolderList > Grid > Border, StartMenu.FolderModal > Grid > Border',
                 'Background:=$PrismMenu','CornerRadius=14','BorderThickness=1','BorderBrush:=$PrismRim')
        self.add('Windows.UI.Xaml.Controls.MenuFlyoutPresenter > Windows.UI.Xaml.Controls.Border',
                 'Background:=$PrismMenu','CornerRadius=11','BorderThickness=1','BorderBrush:=$PrismRim',
                 'Padding=4')

    def notifications(self):
        # Only the individual Quick Settings controls carry a lens. Keep
        # explicit removals of native seams, including the L1 battery row.
        self.brush['PrismTile']=self.brush['PrismWell']
        self.brush['PrismCard']=self.brush['PrismSheet']
        for item in self.rules:
            if ('Background:=$PrismCenter' in item['styles'] or
                item['target'].startswith(('ContentControl#TogglesGroup >','ContentControl#SlidersGroup >'))):
                continue
            item['styles']=[s for s in item['styles']
                            if not s.startswith(('BorderBrush','BorderThickness'))
                            or s in ('BorderThickness=0','BorderBrush=Transparent')]

    def taskbar(self):
        # DockLike in Taskbar Styler 1.11.2 already handles the two native
        # tray trees, real item measurement, overflow and flyout coordinates.
        # Use that layout, including its transparent full-width root, rather
        # than giving the frame a width calculated from one monitor or icon set.
        # https://github.com/ramensoftware/windows-11-taskbar-styling-guide/tree/main/Themes/DockLike
        self.obj['theme']='DockLike'
        p=self.scheme
        d=p.dark
        sky=p.p['sky']
        pearl=blend(sky,p.p['tint'],.56)
        ice=blend(p.sea,WHITE,.50)
        amber=blend(p.sun,WHITE,.47)
        def coat(c,a):
            return '#'+format(a,'02X')+c

        # One continuous light line curves optically into the rounded lip.
        # Its tight core falls beneath the icon art. Leave a quiet centre for
        # the Search field, badges, open applications and native task labels.
        self.brush['PrismDockFilm']=gradient(
            (0,coat(WHITE,71 if d else 205)),(.052,coat(ice,23 if d else 77)),
            (.22,coat(p.base,11)),(.56,coat(p.base,9)),
            (.70,coat(sky,12 if d else 22)),
            (.794,coat(ice if d else p.left,56 if d else 28)),
            (.847,coat(pearl if d else p.right,142 if d else 58)),
            (.87,coat(WHITE,232 if d else 254)),
            (.899,coat(amber if d else p.right,109 if d else 66)),
            (.952,coat(amber if d else p.left,50 if d else 36)),
            (1,coat(BLACK,39 if d else 16)),direction='0,0 0.00018,1')
        self.brush['PrismDockEdge']=gradient(
            (0,coat(p.left,221)),(.085,coat(ice,193)),(.22,coat(p.left,146)),
            (.41,coat(p.mid,78)),(.63,coat(p.mid,61)),
            (.82,coat(p.right,155)),(.93,coat(amber,217)),(1,coat(p.right,236)),
            direction='0,0.37 1,0.63')

        # Compact native search button. Do not alter Windows taskbar preferences.
        search='SearchUx.SearchUI.SearchBoxButton#SearchBox'
        base=search+' > SearchUx.SearchUI.SearchButtonRootGrid'
        self.add(search,'Width=166')
        self.add(base,'Width=166')
        # Force only the local DockLike alignment token to Center. This keeps
        # the user's actual TaskbarAl, app ordering and icon sizes untouched.
        self.add('Taskbar.ExperienceToggleButton#LaunchListButton'
                 '[AutomationProperties.AutomationId=StartButton] > '
                 'Taskbar.TaskListButtonPanel#ExperienceToggleButtonRootPanel',
                 'Tag=Center')
        # The base theme already removes the original full-width fill/stroke.
        # Repaint only its rounded plate and keep that geometry independent of
        # the tray. TrayInFrameWidth is a live DockLike capture. If present,
        # RootGrid includes the gap before the tray and MUST stay transparent.
        self.change('Taskbar.TaskbarFrame > Grid#RootGrid > Taskbar.TaskbarBackground > Grid > Rectangle#BackgroundFill',
                    'Fill=Transparent')
        self.change('Taskbar.TaskbarFrame > Grid#RootGrid > Taskbar.TaskbarBackground > Grid > Rectangle#BackgroundStroke',
                    'Fill=Transparent')
        self.add('Taskbar.TaskbarFrame > Grid#RootGrid',
                 'Margin=0,2,0,3','CornerRadius=22',
                 'Background:={{TrayInFrameWidth==``?`$PrismBar`:skip()}}')
        self.add('Taskbar.TaskbarFrame > Grid#RootGrid > Taskbar.TaskbarBackground > Grid',
                 'Background:={{TrayInFrameWidth==``?`$PrismDockFilm`:`$PrismBar`}}',
                 'BorderBrush:=$PrismDockEdge','BorderThickness=1,1,1,2',
                 'CornerRadius=22')
        self.add('StackPanel#SystemTrayFrameGrid, Grid#SystemTrayFrameGrid',
                 'Background:=$PrismBar','BorderBrush:=$PrismRim',
                 'BorderThickness=1','CornerRadius=19','Padding=5,0,4,0',
                 'Margin=0,2,0,3')

        # Inset only the decorative plate, leaving hitboxes, the indicators
        # and flyout actions in their Windows locations.
        for prefix in ('Grid#IconPanel@CommonStates','Taskbar.TaskListButtonPanel@CommonStates',
                       'SearchUx.SearchUI.SearchButtonRootGrid#'):
            self.change(prefix,'BorderThickness=1','Margin=1,2,1,2',
                        'BorderBrush@InactivePointerOver:=$PrismThread',
                        'BorderBrush@ActiveNormal:=$PrismLip',
                        'BorderBrush@ActivePointerOver:=$PrismRim',
                        'BorderBrush@ActivePressed:=$PrismPaneEdge',
                        'Background@ActivePressed:=$PrismPressed',
                        'Background@InactivePressed:=$PrismPressed')
        self.change('Grid#IconPanel@CommonStates','BorderBrush@MultiWindowActive:=$PrismRim',
                    'BorderBrush@MultiWindowPointerOver:=$PrismThread')
        self.change('Border#SearchPillBackgroundElement','Background:=$PrismWell',
                    'BorderThickness=1','BorderBrush:=$PrismThread')
        self.change('Taskbar.TaskItemThumbnailView >','BorderBrush@PointerOver:=$PrismRim',
                    'BorderThickness@PointerOver=1')
        self.change('Border#HoverFlyoutBackground','CornerRadius=12')
        # The 25H2 host includes an 18 px shadow gutter at 150%. Painting
        # the host fills that gutter. Apply a single blur and its refractive
        # edge only to the actual plate. Never move the native icon grid.
        self.add('Grid#OverflowRootGrid',p.request)
        self.add('Border#OverflowFlyoutBackgroundBorder',
                 'Background:=$PrismFlyout','BorderBrush:=$PrismRim',
                 'BorderThickness=1','CornerRadius=14')
        self.add('Grid#OverflowRootGrid > * > SystemTray.NotifyIconView > Grid@CommonStates',
                 'CornerRadius=8','Background@PointerOver:=$PrismHover',
                 'Background@Pressed:=$PrismPressed')
        self.add('MenuFlyoutPresenter > Border','Background:=$PrismFlyout',
                 'CornerRadius=11','BorderBrush:=$PrismRim','BorderThickness=1')

    def apply(self, kind):
        if kind!='taskbar':
            self.quiet()
        getattr(self,kind)()
        from shell_details import taskbar,secondary
        if kind=='taskbar': taskbar(self)
        else: secondary(self,kind)
        referenced={name for item in self.rules for line in item['styles']
                    for name in re.findall(r'\$(\w+)',line)}
        self.obj['styleConstants']=[key+'='+value for key,value in self.brush.items()
                                    if key in referenced]
        assert referenced<=self.brush.keys()



def check_button_contrast(scheme, constants):
    # Approximate the hardest case for an active button: maximum opposing
    # backdrop through the tint. The real desktop compositor still needs QA.
    def luminance(color):
        def linear(n):
            s=n/255
            return s/12.92 if s<=.04045 else ((s+.055)/1.055)**2.4
        return sum(linear(n)*k for n,k in zip(rgb(color),(.2126,.7152,.0722)))
    brushes={k:ET.fromstring(v) for k,v in (s.split('=',1) for s in constants)}
    bar=brushes['PrismBar'].attrib
    surface=blend(WHITE if scheme.dark else BLACK,bar['TintColor'][1:],float(bar['TintOpacity']))
    for name in ('PrismActiveHover','PrismActive','PrismHover','PrismPressed'):
        for stop in brushes[name]:
            value=stop.attrib['Color'][1:]
            color=blend(surface,value[2:],int(value[:2],16)/255)
            lo,hi=sorted((luminance(color),luminance(scheme.text)))
            assert (hi+.05)/(lo+.05)>=4.5,(scheme.p['name'],name,color)


def verify(fields,schema,scheme,kind):
    assert all(type(v) in (str,int) for v in fields.values())
    obj=common.nest(fields)
    common.validate(obj,schema)
    common.checkstyles(obj)
    if kind=='taskbar':
        check_button_contrast(scheme,obj['styleConstants'])
    serialized=yaml.safe_dump(obj,sort_keys=False,allow_unicode=True,width=1600)
    assert common.flat(yaml.safe_load(serialized))==fields
    if kind=='context':
        assert fields['materialsAndTint.theme']==('dark' if scheme.dark else 'light')
        assert fields['materialsAndTint.matchMenuForeground']==1
    else:
        assert {s for s in fields.values() if isinstance(s,str) and s.startswith('RequestedTheme=')}=={scheme.request}
    resources={s.split('=',1)[0] for s in obj.get('themeResourceVariables',[])}
    for value in fields.values():
        if not isinstance(value,str): continue
        for k in re.findall(r'\{ThemeResource (Prism\w+)\}',value):
            assert {k+'@Light',k+'@Dark'}<=resources
        assert 'AppsUseLightTheme' not in value
    assert 'AppsUseLightTheme' not in fields


def build():
    assert __debug__, 'Run with assertions enabled'
    from notifications import build as notification_profile
    inputs={}
    for key,_,mod,*_ in common.exact:
        slug=mod.lower().replace(' ','-')
        inputs[slug]=(key,json.loads(read(ROOT/(key+'.json'))),yaml.safe_load(read(ROOT/(slug+'.schema'))))
    assert len(inputs)==5
    notification='windows-11-notification-center-styler'
    inputs[notification]=('notifications',None,yaml.safe_load(read(ROOT/(notification+'.schema'))))
    profiles={}
    for palette in palettes():
        for mode in 'DL':
            scheme=Scheme(palette,mode=='D')
            ref=str(palette['i'])+mode
            profiles[ref]={}
            for slug,(kind,template,schema) in inputs.items():
                if kind=='notifications':
                    model=common.nest(notification_profile(scheme))
                    Surfaces(scheme,model).apply(kind)
                    fields=common.flat(model)
                else:
                    fields=scheme.transform(kind,template)
                verify(fields,schema,scheme,kind)
                profiles[ref][slug]=fields
    assert list(profiles)==[str(i)+m for i in range(15) for m in 'DL']
    for slug in inputs:
        assert len({json.dumps(state[slug],sort_keys=True) for state in profiles.values()})==30,slug
    raw=json.dumps(profiles,ensure_ascii=False,separators=(',',':')).encode('utf-8')
    assert json.loads(raw)==profiles
    dest=ROOT/'profiles.json'
    if not dest.exists() or dest.read_bytes()!=raw:
        dest.write_bytes(raw)
    print(f'Validated {len(profiles)} profiles x {len(inputs)} modules, {len(raw)} bytes')


if __name__=='__main__':
    build()
