# 项目不再开发 - 2026/11/11
功能已经被ahk脚本替代，本项目不再开发。
具体可以见 [AHKDeck](https://gitee.com/qiuzongman/AHKDeck) 和 [ahk-v2叫本仓库](https://gitee.com/qiuzongman/ahk-v2-scripts) 。

# OpenWithCleaner / 打开方式清理工具

清理 Windows 右键菜单「打开方式」中的残留条目，释放注册表，消除混乱。

> 仓库: [Gitee](https://gitee.com/qiuzongman/open-with-cleaner) | [GitHub](https://github.com/zongmanqiu/OpenWithCleaner)

**[⬇️ 下载最新版 (1.0.1)](https://gitee.com/qiuzongman/open-with-cleaner/releases/download/1.0.1/OpenWithCleaner_1.0.1.zip)**

- **版本**：1.0.1
- **作者**：邱宗满（qiuzongman@foxmail.com）
- **项目地址**：<https://gitee.com/qiuzongman/open-with-cleaner>
- **许可**：AGPL-3.0

## 功能

| 功能 | 说明 |
|------|------|
| 全方位扫描 | 扫描 10+ 个注册表路径（HKCU / HKCR / HKLM），覆盖所有「打开方式」条目 |
| 状态检测 | 自动识别条目是否有效（exe 是否存在、ProgID 是否完整） |
| 批量删除 | 复选框多选 + 全选，一次清理多个条目 |
| 历史还原 | 每次删除自动备份，支持恢复到任意历史版本 |
| 多语言 | 中文 / 英文界面，自动检测系统语言 |
| 一键复制路径 | 点击 📋 图标即可复制注册表路径到剪贴板 |

## 扫描路径

| 路径 | 来源显示 | 说明 |
|------|---------|------|
| `HKCU\...\FileExts` | MRU List / ProgId | 每个扩展名的最近使用列表 |
| `HKCU\...\Applications` | App Registration | 用户级程序注册 |
| `HKCU\Software\Classes` | ProgId Registration | 用户级 ProgID 注册 |
| `HKCR\*\OpenWithList` | Global MRU | 全局最近使用 |
| `HKCR\SystemFileAssociations` | System MRU | 系统文件类型关联 |
| `HKCR\.ext\OpenWithProgids` | ProgId | 系统级关联标识 |
| `HKLM\...\App Paths` | App Path | 程序路径注册 |
| `HKCU\...\RecentApps` | Recent App | 最近使用应用缓存 |
| `HKCR\...\AppModel\...` | Store App | 商店应用（AppX）残留 |

## 使用方法

1. 双击 `OpenWithCleaner.exe`
2. 点击 **Refresh** 扫描注册表
3. 勾选要清理的条目，点击 **Delete**
4. 如需恢复，点击 **History** → 选择备份 → **Restore**

> ⚠️ 本工具默认以非管理员权限运行，只能修改 HKCU 注册表路径。
> 如需清理 HKLM 内容，请右键 → 以管理员身份运行。
