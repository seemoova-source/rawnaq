#!/usr/bin/env python3
"""روّنق بريدج — خادم محلي متوافق مع OpenAI، يشغّل التعرف على الكلام على جهازك.

التطبيق يرسل الصوت داخل طلب /v1/chat/completions كجزء input_audio. هذا الخادم
يفرّغ الصوت محليًا بـ faster-whisper، ثم:
  - إن لم تحدد --upstream: يعيد النص المفرّغ كما هو (يكفي للترجمة والملاحظات).
  - إن حددت --upstream: يرسل النص إلى نموذج نصي (محلي أو سحابي) ويعيد جوابه.

التشغيل:
    pip install faster-whisper
    python rawnaq_bridge.py --model small --port 8080 --key "مفتاح-طويل"

ثم في التطبيق: خدمتي الخاصة ← العنوان: http://<IP-اللابتوب>:8080/v1 ← المفتاح نفسه.
"""
from __future__ import annotations

import argparse
import base64
import json
import os
import sys
import tempfile
import threading
import time
import urllib.request
import uuid
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

TRANSCRIBER = None          # set by load_transcriber()
MODEL_NAME = "rawnaq-whisper"
UPSTREAM = None             # e.g. http://127.0.0.1:11434/v1
UPSTREAM_MODEL = None
UPSTREAM_KEY = None
SHARED_KEY = None
STUB = False


def load_transcriber(size: str, device: str, compute: str):
    """Return a function (path) -> str. Uses faster-whisper when available."""
    global TRANSCRIBER
    if STUB:
        def stub(_path: str) -> str:
            return "[نص تجريبي من البريدج]"
        TRANSCRIBER = stub
        return
    try:
        from faster_whisper import WhisperModel  # type: ignore
    except Exception as exc:  # noqa: BLE001
        print(f"faster-whisper غير مثبّت: {exc}", file=sys.stderr)
        print("ثبّته بالأمر:  pip install faster-whisper", file=sys.stderr)
        raise SystemExit(2)
    model = WhisperModel(size, device=device, compute_type=compute)

    def transcribe(path: str) -> str:
        segments, _info = model.transcribe(path, vad_filter=True)
        return " ".join(s.text.strip() for s in segments).strip()

    TRANSCRIBER = transcribe


def decode_audio(part: dict) -> str:
    """Write the base64 audio of one input_audio part to a temp file, return its path."""
    data = (part.get("input_audio") or {}).get("data") or ""
    fmt = ((part.get("input_audio") or {}).get("format") or "wav").lower()
    raw = base64.b64decode(data)
    suffix = ".wav" if fmt == "wav" else f".{fmt}"
    fd, path = tempfile.mkstemp(suffix=suffix, prefix="rawnaq-")
    with os.fdopen(fd, "wb") as f:
        f.write(raw)
    return path


def audio_parts(messages: list) -> list:
    out = []
    for msg in messages:
        content = msg.get("content")
        if isinstance(content, list):
            for part in content:
                if isinstance(part, dict) and part.get("type") == "input_audio":
                    out.append(part)
    return out


def replace_audio(messages: list, text: str) -> list:
    """Swap every audio part for a text part carrying the transcript."""
    out = []
    for msg in messages:
        content = msg.get("content")
        if isinstance(content, list):
            new = []
            for part in content:
                if isinstance(part, dict) and part.get("type") == "input_audio":
                    new.append({"type": "text", "text": text})
                else:
                    new.append(part)
            out.append({**msg, "content": new})
        else:
            out.append(msg)
    return out


def call_upstream(messages: list, stream: bool):
    body = json.dumps({"model": UPSTREAM_MODEL, "messages": messages, "stream": False}).encode()
    req = urllib.request.Request(UPSTREAM.rstrip("/") + "/chat/completions", data=body,
                                 headers={"Content-Type": "application/json",
                                          **({"Authorization": f"Bearer {UPSTREAM_KEY}"} if UPSTREAM_KEY else {})})
    with urllib.request.urlopen(req, timeout=300) as resp:
        data = json.loads(resp.read().decode())
    return data["choices"][0]["message"]["content"]


class Handler(BaseHTTPRequestHandler):
    server_version = "RawnaqBridge/1.0"

    def log_message(self, fmt, *args):  # keep the console readable
        sys.stderr.write("%s - %s\n" % (self.address_string(), fmt % args))

    def _auth_ok(self) -> bool:
        if not SHARED_KEY:
            return True
        header = self.headers.get("Authorization", "")
        return header == f"Bearer {SHARED_KEY}"

    def _json(self, code: int, payload: dict):
        body = json.dumps(payload, ensure_ascii=False).encode()
        self.send_response(code)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self):  # noqa: N802
        if not self._auth_ok():
            return self._json(401, {"error": {"message": "مفتاح غير صحيح"}})
        if self.path.rstrip("/") in ("/v1/models", "/models"):
            return self._json(200, {"object": "list", "data": [
                {"id": MODEL_NAME, "object": "model", "owned_by": "rawnaq"}]})
        if self.path.rstrip("/") in ("/health", "/"):
            return self._json(200, {"ok": True, "model": MODEL_NAME, "upstream": UPSTREAM})
        return self._json(404, {"error": {"message": "غير موجود"}})

    def do_POST(self):  # noqa: N802
        if not self._auth_ok():
            return self._json(401, {"error": {"message": "مفتاح غير صحيح"}})
        path = self.path.rstrip("/")
        if path not in ("/v1/chat/completions", "/chat/completions"):
            return self._json(404, {"error": {"message": "غير موجود"}})
        length = int(self.headers.get("Content-Length") or 0)
        try:
            req = json.loads(self.rfile.read(length).decode() or "{}")
        except Exception:  # noqa: BLE001
            return self._json(400, {"error": {"message": "JSON غير صالح"}})

        messages = req.get("messages") or []
        parts = audio_parts(messages)
        temp_paths = []
        try:
            texts = []
            for part in parts:
                path_ = decode_audio(part)
                temp_paths.append(path_)
                texts.append(TRANSCRIBER(path_))
        finally:
            for p in temp_paths:
                try:
                    os.unlink(p)
                except OSError:
                    pass

        transcript = " ".join(t for t in texts if t).strip()
        if UPSTREAM:
            answer = call_upstream(replace_audio(messages, transcript), bool(req.get("stream")))
        else:
            answer = transcript

        if req.get("stream"):
            self.send_response(200)
            self.send_header("Content-Type", "text/event-stream; charset=utf-8")
            self.send_header("Cache-Control", "no-cache")
            self.end_headers()
            chunk = {"id": f"chatcmpl-{uuid.uuid4().hex[:12]}", "object": "chat.completion.chunk",
                     "created": int(time.time()), "model": MODEL_NAME,
                     "choices": [{"index": 0, "delta": {"role": "assistant", "content": answer},
                                  "finish_reason": None}]}
            self.wfile.write(f"data: {json.dumps(chunk, ensure_ascii=False)}\n\n".encode())
            done = {"id": chunk["id"], "object": "chat.completion.chunk", "created": chunk["created"],
                    "model": MODEL_NAME, "choices": [{"index": 0, "delta": {}, "finish_reason": "stop"}]}
            self.wfile.write(f"data: {json.dumps(done, ensure_ascii=False)}\n\n".encode())
            self.wfile.write(b"data: [DONE]\n\n")
            self.wfile.flush()
            return
        self._json(200, {"id": f"chatcmpl-{uuid.uuid4().hex[:12]}", "object": "chat.completion",
                         "created": int(time.time()), "model": MODEL_NAME,
                         "choices": [{"index": 0, "message": {"role": "assistant", "content": answer},
                                      "finish_reason": "stop"}]})


def main():
    global UPSTREAM, UPSTREAM_MODEL, UPSTREAM_KEY, SHARED_KEY, MODEL_NAME, STUB
    ap = argparse.ArgumentParser(description="روّنق بريدج: تفريغ صوتي محلي بواجهة OpenAI")
    ap.add_argument("--host", default="0.0.0.0")
    ap.add_argument("--port", type=int, default=8080)
    ap.add_argument("--model", default="small", help="حجم نموذج whisper: tiny/base/small/medium/large-v3")
    ap.add_argument("--device", default="auto")
    ap.add_argument("--compute", default="int8")
    ap.add_argument("--key", default=None, help="مفتاح مشترك مطلوب من التطبيق (موصى به)")
    ap.add_argument("--upstream", default=None, help="عنوان خدمة نصية متوافقة مع OpenAI (اختياري)")
    ap.add_argument("--upstream-model", default=None)
    ap.add_argument("--upstream-key", default=None)
    ap.add_argument("--name", default="rawnaq-whisper", help="اسم النموذج الذي يعرضه /v1/models")
    ap.add_argument("--stub", action="store_true", help="للتجربة بلا نموذج: يعيد نصًا ثابتًا")
    args = ap.parse_args()

    MODEL_NAME = args.name
    SHARED_KEY = args.key
    UPSTREAM = args.upstream
    UPSTREAM_MODEL = args.upstream_model
    UPSTREAM_KEY = args.upstream_key
    STUB = args.stub
    load_transcriber(args.model, args.device, args.compute)

    server = ThreadingHTTPServer((args.host, args.port), Handler)
    print(f"روّنق بريدج يعمل على http://{args.host}:{args.port}/v1  (نموذج التفريغ: {args.model})")
    print("في التطبيق: خدمتي الخاصة ← العنوان http://<IP-اللابتوب>:%d/v1" % args.port)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        print("\nإيقاف.")


if __name__ == "__main__":
    main()
