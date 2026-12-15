"""使うアイコンだけに絞った Material Symbols Rounded の woff2 を作る（Icons.cs の一覧と同じ名前を並べる）。

使い方（Python 3 と fonttools・brotli が要る: pip install fonttools brotli）:
    python tools/make-icon-font.py <DesignReference のフォルダ> wwwroot/fonts/icons/MaterialSymbolsRounded.subset.woff2

線の太さ 400・塗りなし・サイズ 24 に固定して、字形を文字コードで引く（ligature は使わない）。
元のフォントと LICENSE（Apache-2.0）は DesignReference の fonts/ にある。
"""
import sys
from fontTools import subset
from fontTools.ttLib import TTFont
from fontTools.varLib import instancer

NAMES = ["account_tree", "domain", "apartment", "group", "person", "check_circle", "block", "remove", "delete", "add",
         "save", "login", "logout", "info", "error", "lock_open", "lock", "help", "badge", "shield"]

root, out = sys.argv[1], sys.argv[2]
codepoints = {}
with open(f"{root}/fonts/MaterialSymbolsRounded.codepoints", encoding="utf-8") as f:
    for line in f:
        name, code = line.split()
        codepoints[name] = int(code, 16)

font = TTFont(f"{root}/fonts/MaterialSymbolsRounded.woff2")
font = instancer.instantiateVariableFont(font, {"wght": 400, "FILL": 0, "GRAD": 0, "opsz": 24})
options = subset.Options()
options.flavor = "woff2"
options.layout_features = []
subsetter = subset.Subsetter(options)
subsetter.populate(unicodes=[codepoints[n] for n in NAMES])
subsetter.subset(font)
font.flavor = "woff2"
font.save(out)
