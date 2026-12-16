"""SnapLite 音频转文字 —— 流式识别 + 高精度重识别服务。

C# 侧把 16 kHz 单声道 float32 PCM 写进 stdin：
- 流式小模型负责边说边出字（partial / final，快到没有等待感）
- 每一句定稿后，把这句的音频交给离线大模型再认一遍，
  结果以 refine 消息回传（带 index），界面用更准的版本覆盖那一行

不传 --refine-model 就退化成纯流式，行为和以前一样。
"""

import argparse
import json
import os
import queue
import sys
import threading
import time

import numpy as np


def emit(obj):
    sys.stdout.write(json.dumps(obj, ensure_ascii=False) + "\n")
    sys.stdout.flush()


def pick(model_dir, *names):
    for name in names:
        path = os.path.join(model_dir, name)
        if os.path.exists(path):
            return path
    raise SystemExit(f"模型文件缺失：{names} 不在 {model_dir}")


def build_stream(model_dir):
    import sherpa_onnx

    return sherpa_onnx.OnlineRecognizer.from_transducer(
        tokens=pick(model_dir, "tokens.txt"),
        encoder=pick(model_dir, "encoder-epoch-99-avg-1.int8.onnx", "encoder-epoch-99-avg-1.onnx"),
        decoder=pick(model_dir, "decoder-epoch-99-avg-1.onnx", "decoder-epoch-99-avg-1.int8.onnx"),
        joiner=pick(model_dir, "joiner-epoch-99-avg-1.int8.onnx", "joiner-epoch-99-avg-1.onnx"),
        num_threads=2,
        sample_rate=16000,
        feature_dim=80,
        decoding_method="greedy_search",
        enable_endpoint_detection=True,
        rule1_min_trailing_silence=2.4,
        rule2_min_trailing_silence=1.2,
        rule3_min_utterance_length=20.0,
    )


def build_offline(model_dir):
    import sherpa_onnx

    return sherpa_onnx.OfflineRecognizer.from_paraformer(
        paraformer=pick(model_dir, "model.int8.onnx", "model.onnx"),
        tokens=pick(model_dir, "tokens.txt"),
        num_threads=4,
        sample_rate=16000,
        feature_dim=80,
        decoding_method="greedy_search",
    )


def refine_worker(model_dir, jobs):
    """后台重识别：吃 (index, audio)，吐 refine 消息。"""
    recognizer = None
    try:
        recognizer = build_offline(model_dir)
        emit({"type": "refine-ready"})
    except Exception as ex:  # noqa: BLE001
        emit({"type": "error", "message": f"高精度模型加载失败：{ex}"})

    while True:
        item = jobs.get()
        if item is None:
            return
        index, audio = item
        if recognizer is None or len(audio) < 8000:      # 半秒以下的碎片不值得再认
            continue
        try:
            stream = recognizer.create_stream()
            stream.accept_waveform(16000, audio)
            recognizer.decode_stream(stream)
            text = stream.result.text.strip()
            if text:
                emit({"type": "refine", "index": index, "text": text})
        except Exception as ex:  # noqa: BLE001
            emit({"type": "error", "message": f"高精度识别失败：{ex}"})


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--model", required=True)
    parser.add_argument("--refine-model", default="")
    parser.add_argument("--wav", default="", help="调试用：直接读 16k/mono/s16 的 wav")
    args = parser.parse_args()

    try:
        recognizer = build_stream(args.model)
    except Exception as ex:  # noqa: BLE001
        emit({"type": "error", "message": f"加载模型失败：{ex}"})
        return 1

    jobs = None
    if args.refine_model:
        jobs = queue.Queue()
        threading.Thread(target=refine_worker, args=(args.refine_model, jobs), daemon=True).start()

    emit({"type": "ready"})

    if args.wav:
        import wave

        with wave.open(args.wav, "rb") as handle:
            pcm = handle.readframes(handle.getnframes())
        source = np.frombuffer(pcm, dtype=np.int16).astype(np.float32) / 32768.0
        cursor = {"at": 0}

        def read_chunk(n):
            at = cursor["at"]
            if at >= len(source):
                return b""
            part = source[at : at + n]
            cursor["at"] = at + n
            return part.tobytes()
    else:
        stdin = sys.stdin.buffer

        def read_chunk(n):
            raw = stdin.read(n * 4)
            if len(raw) % 4:
                raw = raw[: len(raw) - (len(raw) % 4)]
            return raw

    stream = recognizer.create_stream()
    chunk = 3200                      # 0.2 秒
    total = 0
    last_text = ""
    silence = 0
    started = 0.0
    seg = []                          # 当前这句攒下来的音频
    final_index = 0

    while True:
        raw = read_chunk(chunk)
        if not raw:
            break
        samples = np.frombuffer(raw, dtype=np.float32)

        stream.accept_waveform(16000, samples)
        seg.append(samples)
        total += len(samples)
        now = total / 16000.0

        while recognizer.is_ready(stream):
            recognizer.decode_stream(stream)

        text = recognizer.get_result(stream).strip()
        energy = float(np.sqrt(np.mean(samples * samples))) if len(samples) else 0.0
        if energy < 0.0025:
            silence += len(samples)
        else:
            silence = 0

        if text and text != last_text:
            if not last_text:
                started = now
            emit({"type": "partial", "text": text})
            last_text = text

        endpoint = False
        try:
            endpoint = bool(recognizer.is_endpoint(stream))
        except Exception:  # noqa: BLE001
            endpoint = False

        if text and (endpoint or silence > 16000 * 0.9):
            emit({"type": "final", "text": text.strip(), "t": round(started, 2), "index": final_index})
            if jobs is not None and seg:
                audio = np.concatenate(seg)
                # 去掉尾部 0.15 秒：端点是靠静音判的，这段里常常已经混进下一句的起音
                jobs.put((final_index, audio[: max(0, len(audio) - 2400)]))
            final_index += 1
            recognizer.reset(stream)
            last_text = ""
            silence = 0
            started = now
            seg = []

    tail = recognizer.get_result(stream).strip() if last_text else ""
    if tail:
        emit({"type": "final", "text": tail, "t": round(started, 2), "index": final_index})
        if jobs is not None and seg:
            audio = np.concatenate(seg)
            jobs.put((final_index, audio[: max(0, len(audio) - 2400)]))
        final_index += 1

    if jobs is not None:
        jobs.put(None)
        # 给后台一点时间把最后几句认完，但别无限等
        deadline = time.time() + 6.0
        while time.time() < deadline and not jobs.empty():
            time.sleep(0.05)
        time.sleep(0.5)

    emit({"type": "done"})
    return 0


if __name__ == "__main__":
    sys.exit(main())
