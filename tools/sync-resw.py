# -*- coding: utf-8 -*-
# 把 Strings.{lang}.resx 的键值同步进 Strings/{lang}/Resources.resw（x:Uid 走 PRI）
import re, io, os

ROOT = r"K:\.sources\FishPaper\Strings"
RESX = {"zh-CN": "Strings.zh-CN.resx", "zh-TW": "Strings.zh-TW.resx", "zh-HK": "Strings.zh-HK.resx", "en-US": "Strings.en-US.resx", "en-GB": "Strings.en-GB.resx"}
RESW = {"zh-CN": r"zh-CN\Resources.resw", "zh-TW": r"zh-TW\Resources.resw", "zh-HK": r"zh-HK\Resources.resw", "en-US": r"en-US\Resources.resw", "en-GB": r"en-GB\Resources.resw"}

PATTERN = re.compile(r'<data name="([^"]+)" xml:space="preserve"><value>(.*?)</value></data>', re.S)

for lang in RESW:
    # 读 resx 键值（resx 是权威来源，已带 .Header/.Text/.Content 后缀）
    resx = io.open(os.path.join(ROOT, RESX[lang]), encoding="utf-8").read()
    kv = dict(PATTERN.findall(resx))

    resw_path = os.path.join(ROOT, RESW[lang])
    resw = io.open(resw_path, encoding="utf-8").read()
    existing = set(re.findall(r'<data name="([^"]+)"', resw))

    add = []
    for key, val in kv.items():
        if key in existing or "." not in key:
            continue  # 已存在或代码取词键（无后缀）不进 PRI
        add.append(f'  <data name="{key}" xml:space="preserve">\n    <value>{val}</value>\n  </data>\n')
    if add:
        block = "\n".join(add)
        resw = resw.replace("</root>", block + "</root>")
        io.open(resw_path, "w", encoding="utf-8", newline="\n").write(resw)
    print(f"{lang}: resw +{len(add)} (PRI total now {existing.__len__() + len(add)})")
