"""Portable arithmetic checks. Run from repo using python3 verify/portable.py.
This is not a Windows build. It uses only the common C++/C# integer kernel bodies."""
from pathlib import Path
import sys,tempfile,subprocess,re,xml.etree.ElementTree as ET
base=Path(__file__).resolve().parents[1]
def read(p):return (base/p).read_text(encoding="utf-8-sig")
root=ET.parse(base/'src/Shell.xaml')
ET.parse(base/'src/app.manifest')
names=[el.get('{http://schemas.microsoft.com/winfx/2006/xaml}Name') for el in root.iter()]
names=set(name for name in names if name)
paths=sorted((base/'src').glob('*.cs'))+sorted((base/'tests').glob('*.cs'))
pattern=r'(?<![.\w])(?:Btn|Wire|Get<\w+>|Field|Toggle|Txt|Combo|Set|Items)\("([a-zA-Z0-9]+)"'
controls=set()
for path in paths:
    content=read(path)
    controls.update(re.findall(pattern,content))
    stripped=re.sub(r'//[^\n]*|/\*.*?\*/|@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"|\'(?:\\.|[^\'\\])*\'','',content,flags=re.S)
    pairs={'(':')','{':'}','[':']'}
    stack=[]
    for char in stripped:
        if char in pairs: stack.append(pairs[char])
        if char in pairs.values():assert stack and stack.pop()==char,(path,char)
    assert not stack,path
assert not (controls-names-{'R','C','Edge'}),controls-names
print('XAML and manifest XML, %d named references, %d balanced source files'%(len(controls),len(paths)),flush=True)
for file in ['Start.cmd','Check.cmd','CheckMouse.cmd','Build.cmd']:
    b=(base/file).read_bytes()
    assert b.startswith(b'@echo off\r\n') and b.isascii() and b'\n' not in b.replace(b'\r\n',b''),file
args=read('Reframe.rsp').splitlines()
for required in [r'src\*.cs',r'tests\*.cs',r'/unsafe+',r'/win32manifest:src\app.manifest',r'/resource:src\Shell.xaml,Shell.xaml',r'/win32icon:src\reframe.ico']:
    assert required in args
assert (base/'src/reframe.ico').read_bytes()[:4]==b'\x00\x00\x01\x00'
assert all(x in read('Build.cmd') for x in ['UIAutomationClient.dll','PresentationFramework.dll','--selfcheck','@Reframe.rsp'])
assert 'AssemblyVersion("1.0.0.0")' in read('src/Program.cs') and 'version="1.0.0.0"' in read('src/app.manifest')
print('PASS launcher encoding, compiler inputs, version, resources',flush=True)
kernel=read('src/Kernel.cs')
body=kernel.split("internal static unsafe class Kernel {")[1].strip().rsplit('}',2)[0]
body=body.replace("internal static ","static ")
cpp="#include <stdint.h>\nusing byte=uint8_t;\n"+body+read('verify/cases.cpp')
with tempfile.TemporaryDirectory(prefix='reframe-') as td:
    src=Path(td)/'math.cpp';bin=Path(td)/'math'
    src.write_text(cpp)
    flags=['-std=c++17','-Wall','-Wextra','-Werror','-O2','-fno-omit-frame-pointer']
    if '--sanitize' in sys.argv:flags.extend(['-fsanitize=address,undefined','-no-pie'])
    subprocess.run(['g++',*flags,str(src),'-o',str(bin)],check=True)
    subprocess.run([str(bin)],check=True)

