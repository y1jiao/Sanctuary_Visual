"""发布 GitHub Release 并上传压缩包。

用法：
    1) 在 https://github.com/settings/tokens 建一个 token
       经典 token 勾 repo；fine-grained 选这个仓库 + Contents: Read and write
    2) 把 token 粘进 MSModKit/_token.txt（已 gitignore，不会被提交）
    3) python tools/release.py v1.0.0 _dist/SanctuaryVisual-v1.0.0-win64.zip

只用标准库，不需要装东西。
"""
import json
import os
import sys
import urllib.error
import urllib.request

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OWNER = "y1jiao"
REPO = "Sanctuary_Visual"
API = "https://api.github.com"


def read_token():
    p = os.path.join(ROOT, "_token.txt")
    if not os.path.exists(p):
        sys.exit("缺少 _token.txt，请把 GitHub token 粘进去（只有一行）")
    t = open(p, encoding="utf-8").read().strip()
    if not t:
        sys.exit("_token.txt 是空的")
    return t


def req(url, token, method="GET", data=None, ctype="application/json"):
    r = urllib.request.Request(url, data=data, method=method)
    r.add_header("Authorization", "Bearer " + token)
    r.add_header("Accept", "application/vnd.github+json")
    r.add_header("X-GitHub-Api-Version", "2022-11-28")
    if data is not None:
        r.add_header("Content-Type", ctype)
    try:
        with urllib.request.urlopen(r, timeout=60) as resp:
            body = resp.read()
            return resp.status, (json.loads(body) if body else None)
    except urllib.error.HTTPError as e:
        body = e.read().decode("utf-8", "replace")
        return e.code, body


def main():
    if len(sys.argv) < 3:
        sys.exit(__doc__)
    tag = sys.argv[1]
    zip_path = sys.argv[2]
    if not os.path.exists(zip_path):
        sys.exit("找不到文件: " + zip_path)

    token = read_token()
    asset_name = os.path.basename(zip_path)

    body_text = ("Monster Sanctuary 可视化 Mod 编辑器。\n\n"
                 "解压后直接运行 SanctuaryVisual.exe，选游戏目录，点「安装 / 修复」即可。\n"
                 "用法和构建说明见 README.md。")

    # 已经建过就复用，避免重复
    code, data = req(f"{API}/repos/{OWNER}/{REPO}/releases/tags/{tag}", token)
    if code == 200 and isinstance(data, dict):
        rel = data
        print("Release 已存在，复用 #" + str(rel["id"]))
        # 说明文字也一起更新，免得改了文案还留着旧的
        req(f"{API}/repos/{OWNER}/{REPO}/releases/{rel['id']}", token,
            "PATCH", json.dumps({"body": body_text}).encode("utf-8"))
    else:
        body = {
            "tag_name": tag,
            "name": "圣所可视化 " + tag,
            "body": body_text,
            "draft": False,
            "prerelease": False,
        }
        code, data = req(f"{API}/repos/{OWNER}/{REPO}/releases", token,
                         "POST", json.dumps(body).encode("utf-8"))
        if code not in (200, 201):
            sys.exit("建 Release 失败: " + str(code) + " " + str(data)[:300])
        rel = data
        print("已创建 Release #" + str(rel["id"]) + " -> " + rel["html_url"])

    # 同名附件先删掉，方便重复发布
    code, assets = req(f"{API}/repos/{OWNER}/{REPO}/releases/{rel['id']}/assets", token)
    if code == 200 and isinstance(assets, list):
        for a in assets:
            if a.get("name") == asset_name:
                req(f"{API}/repos/{OWNER}/{REPO}/releases/assets/{a['id']}", token, "DELETE")
                print("删掉旧附件 " + asset_name)

    with open(zip_path, "rb") as f:
        blob = f.read()
    code, data = req(
        f"https://uploads.github.com/repos/{OWNER}/{REPO}/releases/{rel['id']}/assets?name={asset_name}",
        token, "POST", blob, "application/zip")
    if code not in (200, 201):
        sys.exit("上传失败: " + str(code) + " " + str(data)[:300])

    print("上传完成 " + str(data.get("size", 0)) + " 字节")
    print("下载地址: " + str(data.get("browser_download_url")))
    print("发布页:   " + rel["html_url"])


if __name__ == "__main__":
    main()
