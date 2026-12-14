"""Makes two throwaway project files for a compile check while the Unity Editor has the project open:
SkylineSquabble.check.csproj (the game assembly, every file under Assets/Game, so new files are seen)
and SkylineSquabble.autotest.csproj (the same with AUTOTEST defined, so the test scenarios compile too).
    python tools/make_check_csproj.py && dotnet build SkylineSquabble.autotest.csproj -nologo -v q -o <dir>
"""
import re

source = open("SkylineSquabble.csproj", encoding="utf-8-sig").read()
pattern = r'\s*<Compile Include="Assets[\\/]Game[\\/][^"]*" />'
stripped, removed = re.subn(pattern, "", source)
items = '  <ItemGroup>\n    <Compile Include="Assets/Game/**/*.cs" Exclude="Assets/Game/Editor/**" />\n  </ItemGroup>\n</Project>'
check = stripped.replace("</Project>", items)
open("SkylineSquabble.check.csproj", "w", encoding="utf-8").write(check)
autotest = re.sub(r"<DefineConstants>(.*?)</DefineConstants>", lambda m: "<DefineConstants>" + m.group(1) + ";AUTOTEST</DefineConstants>", check)
open("SkylineSquabble.autotest.csproj", "w", encoding="utf-8").write(autotest)
print("explicit compile items replaced:", removed)
