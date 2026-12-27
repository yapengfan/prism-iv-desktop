"""Keep Windows' split buttons and their state machine. Style only their presenters."""


def switches(add, paint):
    main = ('ControlCenter.PaginatedToggleButton#ToggleButton',
            'QuickActions.AccessibleToggleButton#ToggleButton')
    split = ('ControlCenter.PaginatedToggleButton#SplitL2Button',
             'QuickActions.AccessibleToggleButton#SplitL2Button','Button#SplitL2Button')
    # The primary button is either a full 96 DIP pill or one half of a pair.
    # Read its own width. Never assume a slot number, a language or an SSID.
    # Paint complementary halves of one gradient on independently clickable
    # controls. Each still reacts to pointer, keyboard and disabled states.
    for role in ('QuickOn','QuickOnHover','QuickOnDown','QuickKey','QuickHover','QuickDown','QuickHair','QuickRim','QuickRimIn'):
        value=paint[role]
        paint[role+'Tail']=value.replace('StartPoint="0,','StartPoint="-1,')
        paint[role]=value.replace('EndPoint="1,','EndPoint="{{KeyWidth > 68 ? 1 : 2}},')
    for group, tail in ((main,False),(split,True)):
        scoped = ['ContentControl#TogglesGroup > * > '+t for t in group]
        curve='0,22,22,0' if tail else '22,{{KeyWidth < 68 ? 0 : 22}},{{KeyWidth < 68 ? 0 : 22}},22'
        # Both halves carry only the outside rim. Windows still owns two
        # hit regions, keyboard focus, the chevron and connected state.
        edge='0,1,1,1' if tail else '1,1,{{KeyWidth < 68 ? 0 : 1}},1'
        pivot='0,.5' if tail else '{{KeyWidth < 68 ? 1 : 0.5}},.5'
        add(', '.join(scoped), 'CornerRadius=22')
        suffix='Tail' if tail else ''
        press='<ScaleTransform ScaleX=".972" ScaleY=".938"/>'
        add(', '.join(t+' > ContentPresenter@CommonStates' for t in scoped),
            'CornerRadius='+curve,'ActualWidth=>KeyWidth',
            'BorderThickness='+edge,'BorderBrush@Normal:=$QuickHair'+suffix,
            'BorderBrush@PointerOver:=$QuickRim'+suffix,'BorderBrush@Pressed:=$QuickRimIn'+suffix,
            'BorderBrush@Checked:=$QuickRim'+suffix,'BorderBrush@CheckedPointerOver:=$QuickRim'+suffix,
            'BorderBrush@CheckedPressed:=$QuickRimIn'+suffix,
            'OpacityTransition:=<ScalarTransition Duration="0:0:0.12"/>',
            'BackgroundTransition:=<BrushTransition Duration="0:0:0.13"/>',
            'RenderTransformOrigin='+pivot,'RenderTransform@Pressed:='+press,
            'RenderTransform@CheckedPressed:='+press,
            'Opacity@Normal=0.94','Opacity@PointerOver=1','Opacity@Pressed=0.86',
            'Opacity@Checked=0.98','Opacity@CheckedPointerOver=1','Opacity@CheckedPressed=0.87',
            'Background@Normal:=$QuickKey'+suffix,'Background@PointerOver:=$QuickHover'+suffix,
            'Background@Pressed:=$QuickDown'+suffix,'Background@Checked:=$QuickOn'+suffix,
            'Background@CheckedPointerOver:=$QuickOnHover'+suffix,
            'Background@CheckedPressed:=$QuickOnDown'+suffix,
            'Foreground@Checked:=$QuickInk','Foreground@CheckedPointerOver:=$QuickInk',
            'Foreground@CheckedPressed:=$QuickInk')
