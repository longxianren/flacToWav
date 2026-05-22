# FLAC 批量转 WAV

一个 PC 端桌面程序，用于批量导入 `.flac` 文件并导出为 `.wav`。

> 如果 Windows 命令行查看本文档出现乱码，请用支持 UTF-8 的编辑器打开。

## 功能

- 批量添加 FLAC 文件
- 添加文件夹并递归扫描 FLAC
- 输出到原目录或指定输出目录
- 可选择是否覆盖已存在的 WAV
- 显示逐文件转换状态、总进度和失败数量
- 转换中显示当前文件百分比和总体百分比
- 支持取消正在进行的批量任务

## 运行

```powershell
python .\flac_to_wav_app.py
```

也可以双击 `run.bat` 启动。

## 转换后端

程序会按顺序自动检测下面的转换后端：

1. Python `soundfile`
2. `ffmpeg`
3. `flac`

推荐安装 Python 后端：

```powershell
pip install -r requirements.txt
```

或者安装 `ffmpeg` 并确保 `ffmpeg` 命令已加入系统 PATH。

## 打包成 EXE

如需生成 Windows 可执行文件：

```powershell
powershell -ExecutionPolicy Bypass -File .\build_exe.ps1
```

生成文件位于 `dist\FlacToWav.exe`。这个版本不依赖 Python，且已把 `ffmpeg` 嵌入 EXE，用户直接双击即可转换。
