from __future__ import annotations

import shutil
import subprocess
import wave
from dataclasses import dataclass
from pathlib import Path


class ConverterUnavailableError(RuntimeError):
    pass


@dataclass(frozen=True)
class ConverterBackend:
    name: str
    display_name: str


def find_converter_backend() -> ConverterBackend | None:
    if _soundfile_available():
        return ConverterBackend("soundfile", "Python soundfile")
    if shutil.which("ffmpeg"):
        return ConverterBackend("ffmpeg", "ffmpeg")
    if shutil.which("flac"):
        return ConverterBackend("flac", "flac")
    return None


def convert_flac_to_wav(source: Path, output_dir: Path | None = None, overwrite: bool = False) -> Path:
    source = Path(source)
    if source.suffix.lower() != ".flac":
        raise ValueError("不是 FLAC 文件")
    if not source.is_file():
        raise FileNotFoundError(source)

    destination_dir = output_dir or source.parent
    destination_dir.mkdir(parents=True, exist_ok=True)
    destination = destination_dir / f"{source.stem}.wav"

    if destination.exists() and not overwrite:
        raise FileExistsError(f"{destination.name} 已存在")

    backend = find_converter_backend()
    if not backend:
        raise ConverterUnavailableError(
            "未检测到可用转换后端。请安装 ffmpeg，或执行：pip install soundfile numpy"
        )

    if backend.name == "soundfile":
        _convert_with_soundfile(source, destination, overwrite)
    elif backend.name == "ffmpeg":
        _convert_with_ffmpeg(source, destination, overwrite)
    elif backend.name == "flac":
        _convert_with_flac(source, destination, overwrite)
    else:
        raise ConverterUnavailableError("未知转换后端")

    return destination


def _soundfile_available() -> bool:
    try:
        import soundfile  # noqa: F401
    except Exception:
        return False
    return True


def _convert_with_soundfile(source: Path, destination: Path, overwrite: bool) -> None:
    import soundfile as sf

    subtype = _wav_subtype_from_flac(source)
    dtype = "int16" if subtype == "PCM_16" else "int32"
    if destination.exists() and overwrite:
        destination.unlink()

    with sf.SoundFile(str(source), mode="r") as reader:
        with sf.SoundFile(
            str(destination),
            mode="w",
            samplerate=reader.samplerate,
            channels=reader.channels,
            format="WAV",
            subtype=subtype,
        ) as writer:
            for block in reader.blocks(blocksize=65536, dtype=dtype, always_2d=True):
                writer.write(block)


def _wav_subtype_from_flac(source: Path) -> str:
    try:
        import soundfile as sf

        info = sf.info(str(source))
        if "PCM_24" in info.subtype:
            return "PCM_24"
        if "PCM_16" in info.subtype:
            return "PCM_16"
    except Exception:
        pass
    return "PCM_24"


def _convert_with_ffmpeg(source: Path, destination: Path, overwrite: bool) -> None:
    command = [
        "ffmpeg",
        "-hide_banner",
        "-loglevel",
        "error",
        "-y" if overwrite else "-n",
        "-i",
        str(source),
        str(destination),
    ]
    _run(command)


def _convert_with_flac(source: Path, destination: Path, overwrite: bool) -> None:
    command = ["flac", "-d"]
    if overwrite:
        command.append("--force")
    command.extend(["-o", str(destination), str(source)])
    _run(command)


def _run(command: list[str]) -> None:
    result = subprocess.run(command, capture_output=True, text=True, check=False)
    if result.returncode != 0:
        message = result.stderr.strip() or result.stdout.strip() or "转换命令执行失败"
        raise RuntimeError(message)


def create_silent_flac_for_test(path: Path) -> None:
    import soundfile as sf

    path.parent.mkdir(parents=True, exist_ok=True)
    frames = [[0, 0] for _ in range(4410)]
    sf.write(str(path), frames, 44100, subtype="PCM_16", format="FLAC")


def is_valid_wav(path: Path) -> bool:
    with wave.open(str(path), "rb") as wav:
        return wav.getnchannels() > 0 and wav.getframerate() > 0 and wav.getnframes() >= 0
