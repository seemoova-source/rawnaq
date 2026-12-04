package cicada

import java.io.ByteArrayOutputStream
import java.io.InputStream
import java.io.OutputStream
import java.net.HttpURLConnection
import java.net.InetAddress
import java.net.ServerSocket
import java.net.Socket
import java.net.URL
import java.util.Base64

/**
 * The phone's one local address. The app talks OpenAI-style to http://127.0.0.1:PORT/v1/ and
 * this answers: a chat request with audio in it goes to whisper.cpp (/inference) and comes back
 * as a chat reply holding the transcript; everything else goes straight to llama.cpp.
 * Loopback only, nothing here touches the internet.
 */
class LocalProxy(
    private val textBase: String,
    private val hearBase: String,
    private val port: Int = 0,
    private val hearModel: String = "rawnaq-hear",
    /** Called before the first sound goes to whisper: the app starts the engine here, on demand. */
    private val beforeHear: () -> Unit = {},
) {
    private var server: ServerSocket? = null
    @Volatile private var running = false
    val boundPort: Int get() = server?.localPort ?: -1
    val base: String get() = "http://127.0.0.1:$boundPort/v1/"

    fun start(): LocalProxy {
        val s = ServerSocket(port, 16, InetAddress.getByName("127.0.0.1"))
        server = s
        running = true
        Thread({
            while (running) {
                val c = try { s.accept() } catch (_: Exception) { break }
                Thread({ handle(c) }, "local-proxy").apply { isDaemon = true }.start()
            }
        }, "local-proxy-accept").apply { isDaemon = true }.start()
        return this
    }

    fun stop() { running = false; try { server?.close() } catch (_: Exception) {} }

    private fun handle(c: Socket) {
        c.use {
            try {
                it.soTimeout = 300_000
                val input = it.getInputStream().buffered()
                val out = it.getOutputStream()
                val line = readLine(input) ?: return
                val parts = line.split(' ')
                if (parts.size < 2) return
                val method = parts[0]
                val path = parts[1]
                var length = 0
                while (true) {
                    val h = readLine(input) ?: return
                    if (h.isEmpty()) break
                    if (h.startsWith("content-length:", ignoreCase = true)) length = h.substringAfter(':').trim().toIntOrNull() ?: 0
                }
                val body = ByteArray(length)
                var got = 0
                while (got < length) { val n = input.read(body, got, length - got); if (n < 0) break; got += n }
                route(method, path, String(body, Charsets.UTF_8), out)
            } catch (_: Exception) {}
        }
    }

    private fun readLine(i: InputStream): String? {
        val b = ByteArrayOutputStream()
        while (true) {
            val x = i.read()
            if (x < 0) return if (b.size() == 0) null else b.toString("UTF-8")
            if (x == '\n'.code) return b.toString("UTF-8").trimEnd('\r')
            b.write(x)
        }
    }

    private fun route(method: String, path: String, body: String, out: OutputStream) {
        val p = path.substringBefore('?')
        if (method == "POST" && p.endsWith("/chat/completions")) {
            val audio = audioIn(body)
            if (audio != null) { hear(audio, out); return }
        }
        if (method == "GET" && p.endsWith("/models")) {
            // hearing answers under its own name: the app's check wants that model listed too
            val text = fetch(textBase + "models", "GET", null)
            if (text.first != 200) { reply(out, text.first, text.second); return }
            val root = Json.parseObject(text.second) ?: run { reply(out, 502, "{}"); return }
            val data = root["data"].arr().toMutableList()
            data.add(mapOf("id" to hearModel, "object" to "model", "input_modalities" to listOf("text", "audio")))
            reply(out, 200, Json.write(mapOf("object" to "list", "data" to data), pretty = false))
            return
        }
        val r = fetch(textBase + p.substringAfter("/v1/"), method, if (method == "POST") body else null)
        reply(out, r.first, r.second)
    }

    private fun audioIn(body: String): ByteArray? {
        val root = Json.parseObject(body) ?: return null
        for (m in root["messages"].arr()) {
            val content = m.obj()?.get("content") as? List<*> ?: continue
            for (part in content) {
                val a = part.obj()?.get("input_audio").obj() ?: continue
                var d = a["data"].str() ?: continue
                if (d.startsWith("data:")) d = d.substringAfter(',')
                return try { Base64.getDecoder().decode(d) } catch (_: Exception) { null }
            }
        }
        return null
    }

    private fun hear(wav: ByteArray, out: OutputStream) {
        try { beforeHear() } catch (_: Exception) {}
        val boundary = "----rawnaq" + System.nanoTime()
        val b = ByteArrayOutputStream()
        fun field(n: String, v: String) { b.write("--$boundary\r\nContent-Disposition: form-data; name=\"$n\"\r\n\r\n$v\r\n".toByteArray()) }
        b.write("--$boundary\r\nContent-Disposition: form-data; name=\"file\"; filename=\"audio.wav\"\r\nContent-Type: audio/wav\r\n\r\n".toByteArray())
        b.write(wav); b.write("\r\n".toByteArray())
        field("response_format", "json"); field("temperature", "0"); field("language", "auto")
        b.write("--$boundary--\r\n".toByteArray())
        val c = URL(hearBase + "inference").openConnection() as HttpURLConnection
        try {
            c.requestMethod = "POST"; c.doOutput = true; c.connectTimeout = 10_000; c.readTimeout = 240_000
            c.setRequestProperty("Content-Type", "multipart/form-data; boundary=$boundary")
            c.outputStream.use { it.write(b.toByteArray()) }
            val status = c.responseCode
            val text = (if (status < 400) c.inputStream else c.errorStream)?.readBytes()?.toString(Charsets.UTF_8) ?: ""
            if (status != 200) { reply(out, if (status == 503) 503 else 502, "{\"error\":{\"message\":\"hearing engine answered $status\"}}"); return }
            val said = Json.parseObject(text)?.get("text").str()?.trim().orEmpty()
            val tag = Json.parseObject(text)?.get("language").str()?.trim()?.lowercase()
            val arabic = said.count { it in '\u0600'..'\u06FF' } * 2 > said.count { it.isLetter() }
            val code = when {
                arabic -> "ar"
                !tag.isNullOrEmpty() && tag != "auto" -> tag
                said.any { it in '\u4E00'..'\u9FFF' } -> "zh"
                else -> "en"
            }
            val answer = if (said.isEmpty() || said.trim('.', ' ', '[', ']').equals("BLANK_AUDIO", true)) "NONE"
                         else "LANG: $code\nORIGINAL: $said"
            reply(out, 200, Json.write(mapOf(
                "id" to "local-hear", "object" to "chat.completion", "model" to hearModel,
                "choices" to listOf(mapOf("index" to 0, "finish_reason" to "stop",
                    "message" to mapOf("role" to "assistant", "content" to answer))),
            ), pretty = false))
        } catch (e: Exception) {
            reply(out, 503, "{\"error\":{\"message\":\"hearing engine not reachable\"}}")
        } finally { c.disconnect() }
    }

    private fun fetch(url: String, method: String, body: String?): Pair<Int, String> {
        val c = URL(url).openConnection() as HttpURLConnection
        try {
            c.requestMethod = method; c.connectTimeout = 10_000; c.readTimeout = 280_000
            if (body != null) {
                c.doOutput = true
                c.setRequestProperty("Content-Type", "application/json")
                c.outputStream.use { it.write(body.toByteArray()) }
            }
            val status = c.responseCode
            val text = (if (status < 400) c.inputStream else c.errorStream)?.readBytes()?.toString(Charsets.UTF_8) ?: ""
            return status to text
        } catch (e: java.net.ConnectException) {
            return 503 to "{\"error\":{\"message\":\"the model is starting\"}}"
        } finally { c.disconnect() }
    }

    private fun reply(out: OutputStream, status: Int, body: String) {
        val bytes = body.toByteArray(Charsets.UTF_8)
        val reason = when (status) { 200 -> "OK"; 400 -> "Bad Request"; 503 -> "Service Unavailable"; else -> "Status" }
        out.write("HTTP/1.1 $status $reason\r\nContent-Type: application/json\r\nContent-Length: ${bytes.size}\r\nConnection: close\r\n\r\n".toByteArray())
        out.write(bytes); out.flush()
    }
}
