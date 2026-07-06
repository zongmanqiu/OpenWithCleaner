# 构建与打包指南

## 环境要求

- Windows 10/11
- [.NET SDK 9.0](https://dotnet.microsoft.com/zh-cn/download/dotnet/9.0)
- 目标框架：.NET Framework 4.8（Windows 10/11 自带）

## 开发编译

### 方法一：双击 build.bat

```cmd
cd OpenWithCleaner
build.bat
```

### 方法二：命令行

```cmd
cd OpenWithCleaner\main
dotnet publish -c Release -o ..\build -p:DebugType=none
xcopy ..\main\Lang ..\build\lang\ /e /y /i
```

## 输出目录

```
build\
├── OpenWithCleaner.exe        (主程序)
├── OpenWithCleaner.exe.config (运行时配置)
├── lang\                      (语言文件)
│   ├── en.lang
│   └── zh.lang
└── resource\                  (资源文件)
    ├── icon.png
    └── QRcode\                (赞助二维码)
```

## 添加语言

1. 复制 `main\Lang\en.lang` → `main\Lang\ja.lang`
2. 翻译所有等号后的文字
3. 重新编译

## 发布 Release

1. 运行 `build.bat` 编译
2. 将 `build\` 目录下的所有文件打包为 zip
3. 命名格式：`OpenWithCleaner_v版本号.zip`
4. 在 Gitee 创建 Release，上传 zip
