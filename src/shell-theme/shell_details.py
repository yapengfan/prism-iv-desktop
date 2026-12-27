"""Secondary surfaces provided by the six existing 25H2 stylers.

Match named visual-tree roots found in the installed mods. Preserve native
models, automation, focus, dismissals, text editing and all hit targets.
"""


def taskbar(surfaces):
    from quick_rail import rail
    p, add = surfaces.scheme, surfaces.add
    # The hardware OSD has a smaller, transient value control. Its optics are
    # fixed, even when the Win+A rail is set to move. No permanent storyboard.
    add('Grid#ConfirmatorMainGrid', p.request, 'Background:=$PrismFlyout',
        'BorderThickness=1', 'BorderBrush:=$PrismRim', 'CornerRadius=16')
    add('Grid#VolumeConfirmator, Grid#BrightnessConfirmator, Grid#TextConfirmator',
        'Background=Transparent', 'BorderThickness=0')
    add('Grid#VolumeConfirmator > Slider#volumeSlider, '
        'Grid#BrightnessConfirmator > Slider#brightnessSlider',
        'Template:='+rail(p,compact=True))
    # Language switch (Win+Space). Never read composition or clipboard data.
    root = 'WindowsInternal.ComposableShell.Experiences.'
    language = root+'TextInput.Common.InputSwitcher > ContentControl > ContentPresenter > Grid'
    add(language, p.request, 'Background:=$PrismFlyout',
        'BorderThickness=1','CornerRadius=13','BorderBrush:=$PrismRim')
    add(language+' > Border, '+language+' > Grid#OverlayPanel',
        'Background=Transparent','BorderThickness=0','BorderBrush=Transparent')
    # The popup is a transparent carrier. A second plate here doubles the
    # outline and makes a stripe between the language grid and its footer.
    add('Popup > Windows.UI.Xaml.Controls.Border#InputSwitcherPopupBorder',
        'Background=Transparent','BorderBrush=Transparent','BorderThickness=0')
    switch=root+'Switcher.'
    alt=switch+'AltTab > Grid#ModalRootGrid > Border#BackgroundElement'
    add(alt, p.request, 'CornerRadius=16','Background:=$PrismFlyout',
        'BorderThickness=1','BorderBrush:=$PrismRim')
    add(alt+' > '+switch+'SwitchItemList', 'Background=Transparent')
    add(switch+'DynamicFlowPanel#DFCPanel > '+switch+
        'SwitchItemListViewItem > Grid#Root@CommonStates > Border#BackgroundBorder',
        'CornerRadius=9','Background@PointerOver:=$PrismHover',
        'Background@Selected:=$PrismActive','Background@PointerOverSelected:=$PrismActiveHover',
        'Background@Pressed:=$PrismPressed')
    add('Border#VirtualDesktopBarBackground, Border#VirtualDesktopSwitcherBackground, '
        'Border#SnapPickerBorder, Border#SnapBarBorder, '+switch+
        'SnapAssistList > Grid > Border#ListBackground',p.request,
        'Background:=$PrismFlyout','CornerRadius=12','BorderThickness=1','BorderBrush:=$PrismRim')
    add('SnapLayout.SnapLayoutControl@CommonStates > Border#LayoutBorder',
        'CornerRadius=5','Background@PointerOver:=$PrismActiveHover','Background@Pressed:=$PrismPressed')
    add('MenuFlyoutItem > Grid@CommonStates, ToggleMenuFlyoutItem > Grid@CommonStates',
        'CornerRadius=7','Background@PointerOver:=$PrismHover','Background@Pressed:=$PrismPressed')


def secondary(surfaces, kind):
    add=surfaces.add
    p=surfaces.scheme
    if kind=='notifications':
        add('Button#BackButton > ContentPresenter#ContentPresenter@CommonStates',
            'CornerRadius=8','Background@PointerOver:=$PrismWash','Background@Pressed:=$PrismPressed')
        add('ContentControl#PageHeaderContentControl','Background=Transparent','BorderThickness=0')
        # Style the outer surface, not the private network/pairing fields.
        add('Grid#JumpListGrid',p.request,'Background:=$PrismCenter','CornerRadius=12',
            'BorderThickness=1','BorderBrush:=$PrismRim')
        add('Border#JumpListRestyledAcrylic, Border#JumpListAcrylic',
            'Background=Transparent','BorderThickness=0')
        add('JumpViewUI.JumpListListViewItem > Grid#LayoutRoot@CommonStates > Border#BackgroundBorder',
            'CornerRadius=7','Background@PointerOver:=$PrismWash','Background@Pressed:=$PrismPressed')
        add('MenuFlyoutPresenter > Border',p.request,'Background:=$PrismCenter',
            'CornerRadius=11','BorderThickness=1','BorderBrush:=$PrismRim')
    if kind=='settings':
        from palettes import gradient,blend
        base=p.base
        surfaces.brush['PrismDialog']=gradient((0,'#'+blend(base,p.sea,.067)),
            (.42,'#'+base),(.67,'#'+base),(1,'#'+blend(base,p.sun,.06)),direction='0,0 1,1')
        add('Border#BackgroundElement > Grid#DialogSpace',p.request,
            'CornerRadius=11','Background:=$PrismDialog','BorderThickness=0')
        add('Border#BackgroundElement > Grid#DialogSpace > Grid#CommandSpace',
            'Background:=$PrismSheet','BorderThickness=0')
    if kind=='start':
        add('Windows.UI.Xaml.Controls.FlyoutPresenter > Border#BackgroundElement',
            p.request,'CornerRadius=11','Background:=$PrismMenu','BorderThickness=0')
        add('Border#UninstallFlyoutPresenterBorder','Background:=$PrismMenu','CornerRadius=11',
            'BorderThickness=0')
    # Repeated menu rows remain borderless. No disabled state or selection
    # glyph is replaced and no control is filtered by language or label.
    add('MenuFlyoutItem > Grid@CommonStates, ToggleMenuFlyoutItem > Grid@CommonStates, '
        'MenuFlyoutSubItem > Grid@CommonStates',
        'CornerRadius=7','Background@PointerOver:=$PrismWash','Background@Pressed:=$PrismPressed')
