"""Offline schema validation and settings conversion for Prism."""
import re
import xml.etree.ElementTree as ET

exact=[
 ('taskbar','原生任务栏','Windows 11 Taskbar Styler','1.11.2','layers','任务栏底板、窗口悬停和活动指示条。保留 Windows 布局、系统托盘、原有图标和点击方式。','观察活动窗口下方的指示条，再将鼠标停在图标上查看缩略图。'),
 ('start','开始菜单','Windows 11 Start Menu Styler','1.8','grid','为开始面板和搜索框叠加青金薄边，保留当前开始菜单布局。搜索结果网页内容沿用系统外观。','按 Win 键，检查搜索框、固定区和电源菜单能否正常操作。'),
 ('explorer','资源管理器','Windows 11 File Explorer Styler','1.7.2','files','覆盖窗口背景、顶部工具区和支持的现代右键菜单。文件列表、目录树的图标与文字仍由资源管理器绘制。','按 Win + E，检查地址栏、标签页和文件列表。右键单击空白区域，确认新菜单文字清楚。'),
 ('context','经典右键菜单','Explorer Translucent Menus','1.4.1','list','只给资源管理器的经典菜单加深色亚克力与悬停反馈。Windows 11 新式右键菜单由上一项处理，采用不透明底色模拟玻璃。','在文件上按 Shift + F10 或选「显示更多选项」，检查子菜单、图标和文字。'),
 ('settings','Windows 设置','Windows 11 Settings Styler','1.2.1','sliders','统一设置窗口的导航栏、标题区、搜索框与常见设置项。保留系统文字、原生开关、键盘焦点和功能。','按 Win + I，在系统和蓝牙页面切换，检查搜索框、导航选中态与折叠项。')
]
def nest(src):
    obj={}
    for path,v in src.items():
        section=obj
        bits=re.findall(r'[a-zA-Z]\w*|\d+',path)
        assert path==''.join(('['+t+']') if t.isdigit() else ('.' if i else '')+t for i,t in enumerate(bits))
        for j,t in enumerate(bits):
            val=v if j==len(bits)-1 else ([] if bits[j+1].isdigit() else {})
            if t.isdigit():
                assert isinstance(section,list)
                t=int(t)
                if t==len(section): section.append(val)
            else: section.setdefault(t,val)
            section=section[t]
    return obj
def flat(src,path=""):
    d={}
    if isinstance(src,dict):
        for k,v in src.items():d.update(flat(v,path+("." if path else "")+k))
    elif isinstance(src,list):
        for i,v in enumerate(src):d.update(flat(v,path+"["+str(i)+"]"))
    else: d[path]=int(src) if isinstance(src,bool) else src
    return d
def validate(d,schema):
    defs={next(iter(r)):r for r in schema}
    for key,val in d.items():
        assert key in defs, key
        row=defs[key]
        default=row[key]
        if isinstance(default,list):
            nested=default[0]
            if isinstance(nested,list):
                assert isinstance(val,list)
                for item in val: validate(item,nested)
            elif isinstance(nested,dict):validate(val,default)
            else: assert isinstance(val,list) and all(isinstance(i,str) for i in val)
        elif type(default)==bool:
            assert val in (0,1)
            d[key]=bool(val)
        else:
            assert type(val)==type(default),(key,val,default)
            if '$options' in row:assert any(val in r for r in row['$options']),(key,val)
            for tag in ('$min','$max'):
                if tag in row:assert val>=row[tag] if tag=='$min' else val<=row[tag]
def checkstyles(profile):
    styles=profile.get('controlStyles',[])
    consts=dict(s.split('=',1) for s in profile.get('styleConstants',[]))
    for item in styles:
        assert item.get('target') and item.get('styles')
        for rule in item['styles']:
            assert '=' in rule
            for name in re.findall(r'\$(\w+)',rule):assert name in consts,name
            assert not any(i in rule.split('=')[0] for i in ('Visibility','MinWidth','MaxWidth','IsHitTestVisible','IsEnabled'))
    for rule in list(consts.values())+[style.split('=',1)[1] for v in styles for style in v['styles']]:
        if rule.startswith('<'):
            # Windhawk injects snippets into a ResourceDictionary that already
            # supplies the XAML namespace for named template parts.
            ET.fromstring('<Root xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">'+rule+'</Root>')
    assert not any('http' in str(v) or 'file:' in str(v) or 'javascript:' in str(v) for v in flat(profile).values())
    assert not profile.get("webContentCustomJs")
