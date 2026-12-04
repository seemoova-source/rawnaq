package com.wquguru.cicada

import android.content.Context
import cicada.Log
import cicada.LocalProxy
import java.io.File
import java.net.HttpURLConnection
import java.net.URL
import java.security.MessageDigest

/**
 * The models on this phone: llama.cpp answers, whisper.cpp hears, both on loopback only, behind
 * one local address (LocalProxy). The engines ship inside the APK as native libraries; the two
 * model files are fetched once from the public release and checked against their sha256.
 * After that nothing needs the internet.
 */
object LocalModels {
    const val TEXT_PORT = 8080
    const val HEAR_PORT = 8081
    const val PROXY_PORT = 8082
    const val TEXT_ALIAS = "rawnaq-local"
    const val HEAR_ALIAS = "rawnaq-hear"
    const val BASE = "http://127.0.0.1:$PROXY_PORT/v1/"
    private const val RELEASE = "https://github.com/seemoova-source/rawnaq/releases/download/models-android-1.0.0/"

    class Piece(val name: String, val size: Long, val sha256: String)

    val TEXT = Piece("qwen2.5-1.5b-instruct-q4_k_m.gguf", 1_117_320_736, "6a1a2eb6d15622bf3c96857206351ba97e1af16c30d7a74ee38970e434e9407e")
    val HEAR = Piece("ggml-small-q5_1.bin", 190_085_487, "ae85e4a935d7a567bd102fe55afc16bb595bdb618e11b2fc7591bc08120411bb")
    val PIECES = listOf(TEXT, HEAR)

    enum class Phase { Idle, Download, Check, Load, Ready, Failed }

    @Volatile var phase = Phase.Idle; private set
    @Volatile var doneBytes = 0L; private set
    @Volatile var totalBytes = PIECES.sumOf { it.size }
    @Volatile var problem: String? = null; private set
    @Volatile private var working = false
    private var llama: Process? = null
    private var whisper: Process? = null
    private var proxy: LocalProxy? = null
    private val listeners = mutableListOf<() -> Unit>()

    fun onChange(l: () -> Unit): () -> Unit { synchronized(listeners) { listeners.add(l) }; return { synchronized(listeners) { listeners.remove(l) } } }
    private fun changed() { synchronized(listeners) { listeners.toList() }.forEach { it() } }
    private fun set(p: Phase, why: String? = null) { phase = p; problem = why; changed() }

    fun dir(c: Context) = File(c.filesDir, "models").apply { mkdirs() }
    fun file(c: Context, p: Piece) = File(dir(c), p.name)
    fun filesPresent(c: Context) = PIECES.all { file(c, it).let { f -> f.isFile && f.length() == it.size } }
    fun engine(c: Context, name: String) = File(c.applicationInfo.nativeLibraryDir, name)
    val ready get() = phase == Phase.Ready

    /** The app is set to this phone's own models. */
    fun wanted(s: cicada.AppSettings) = s.aiProvider == "custom" && s.aiCustomBase.trim().trimEnd('/') == BASE.trimEnd('/')

    /** First run with no key of any kind: this phone's own models, nothing to enter. */
    fun applyDefault(s: cicada.AppSettings, firstRun: Boolean): Boolean {
        val hasKey = cicada.Paths.keyFile(s.aiProvider).isFile
        if (wanted(s) || (!firstRun && hasKey)) return false
        s.aiProvider = "custom"
        s.aiCustomBase = BASE
        s.aiModels["custom"] = TEXT_ALIAS
        s.aiHearModels["custom"] = HEAR_ALIAS
        return true
    }

    /** Fetches what is missing, starts the engines, and waits until the text model answers. */
    /** Run once the text model answers: the app checks its AI service then. */
    @Volatile var onReady: (() -> Unit)? = null

    fun prepare(c: Context) {
        if (working || phase == Phase.Ready) return
        working = true
        Thread({
            try {
                run(c)
                onReady?.invoke()
            } catch (e: Exception) {
                Log.d("local: failed ${e.javaClass.simpleName} ${e.message}")
                set(Phase.Failed, e.message ?: e.javaClass.simpleName)
            } finally { working = false }
        }, "local-models").start()
    }

    fun retry(c: Context) { if (phase == Phase.Failed) { phase = Phase.Idle; prepare(c) } }

    private fun run(c: Context) {
        if (!engine(c, "libllama_server.so").isFile) throw IllegalStateException("المحرك غير موجود في هذا الإصدار لجهازك (${android.os.Build.SUPPORTED_ABIS.firstOrNull() ?: "؟"}). نزّل أحدث إصدار من صفحة الإصدارات على GitHub.")
        doneBytes = PIECES.sumOf { file(c, it).let { f -> if (f.isFile && f.length() == it.size) it.size else 0L } }
        for (p in PIECES) {
            val f = file(c, p)
            if (f.isFile && f.length() == p.size) continue
            set(Phase.Download)
            fetch(c, p)
        }
        set(Phase.Load)
        startProxy(c)
        startText(c)
        if (!waitText(300_000)) throw IllegalStateException("the model did not start")
        Log.d("local: ready")
        set(Phase.Ready)
        Thread { try { startHear(c) } catch (_: Exception) {} }.start()
    }

    private fun fetch(c: Context, p: Piece) {
        val part = File(dir(c), p.name + ".part")
        val before = doneBytes - 0
        var attempts = 0
        while (true) {
            try {
                val have = if (part.isFile) part.length() else 0L
                if (have == p.size) break
                val u = URL(RELEASE + p.name)
                val conn = u.openConnection() as HttpURLConnection
                conn.connectTimeout = 20_000; conn.readTimeout = 30_000
                if (have > 0) conn.setRequestProperty("Range", "bytes=$have-")
                val code = conn.responseCode
                if (code != 200 && code != 206) throw IllegalStateException("download answered $code")
                val append = code == 206
                if (!append && part.exists()) part.delete()
                java.io.FileOutputStream(part, append).use { out ->
                    conn.inputStream.use { i ->
                        val buf = ByteArray(256 * 1024)
                        var last = 0L
                        while (true) {
                            val n = i.read(buf); if (n < 0) break
                            out.write(buf, 0, n)
                            doneBytes += n
                            val now = System.currentTimeMillis()
                            if (now - last > 300) { last = now; changed() }
                        }
                    }
                }
                if (part.length() != p.size) throw java.io.IOException("cut short")
                break
            } catch (e: Exception) {
                if (++attempts >= 8) throw java.io.IOException("download failed: ${e.message}")
                Log.d("local: download retry $attempts ${e.javaClass.simpleName}")
                doneBytes = PIECES.sumOf { x -> if (x === p) (if (part.isFile) part.length() else 0L) else file(c, x).let { f -> if (f.isFile && f.length() == x.size) x.size else 0L } }
                Thread.sleep(3000)
            }
        }
        set(Phase.Check)
        val md = MessageDigest.getInstance("SHA-256")
        part.inputStream().use { i -> val b = ByteArray(1 shl 20); while (true) { val n = i.read(b); if (n < 0) break; md.update(b, 0, n) } }
        val sum = md.digest().joinToString("") { "%02x".format(it) }
        if (sum != p.sha256) { part.delete(); doneBytes = 0; throw java.io.IOException("the file did not match its fingerprint, try again") }
        if (!part.renameTo(file(c, p))) throw java.io.IOException("could not save the model")
        Log.d("local: ${p.name} verified")
    }

    private fun threads() = (Runtime.getRuntime().availableProcessors() / 2).coerceIn(2, 4).toString()

    private fun launch(c: Context, vararg args: String, log: String): Process {
        val pb = ProcessBuilder(*args).redirectErrorStream(true)
        pb.redirectOutput(ProcessBuilder.Redirect.appendTo(File(c.cacheDir, log)))
        pb.directory(c.filesDir)
        return pb.start()
    }

    private fun answering(port: Int): Boolean = try {
        val conn = URL("http://127.0.0.1:$port/${if (port == TEXT_PORT) "v1/models" else ""}").openConnection() as HttpURLConnection
        conn.connectTimeout = 800; conn.readTimeout = 1500
        conn.responseCode in 200..299
    } catch (_: Exception) { false }

    @Synchronized private fun startText(c: Context) {
        if (llama?.isAlive == true || answering(TEXT_PORT)) return
        llama = launch(c, engine(c, "libllama_server.so").path, "-m", file(c, TEXT).path, "--host", "127.0.0.1",
            "--port", "$TEXT_PORT", "-c", "4096", "-t", threads(), "--alias", TEXT_ALIAS, log = "llama.log")
        Log.d("local: llama-server started")
    }

    @Synchronized fun startHear(c: Context) {
        if (whisper?.isAlive == true || answering(HEAR_PORT)) return
        whisper = launch(c, engine(c, "libwhisper_server.so").path, "-m", file(c, HEAR).path, "--host", "127.0.0.1",
            "--port", "$HEAR_PORT", "-t", threads(), "-l", "auto", log = "whisper.log")
        Log.d("local: whisper-server started")
        val until = System.currentTimeMillis() + 60_000
        while (System.currentTimeMillis() < until && !answering(HEAR_PORT)) Thread.sleep(400)
    }

    private fun waitText(ms: Long): Boolean {
        val until = System.currentTimeMillis() + ms
        while (System.currentTimeMillis() < until) {
            if (answering(TEXT_PORT)) return true
            if (llama?.isAlive == false) { Log.d("local: llama-server exited ${llama?.exitValue()}"); return false }
            Thread.sleep(1000)
        }
        return false
    }

    @Synchronized private fun startProxy(c: Context) {
        if (proxy != null) return
        proxy = LocalProxy("http://127.0.0.1:$TEXT_PORT/v1/", "http://127.0.0.1:$HEAR_PORT/", PROXY_PORT, HEAR_ALIAS,
            beforeHear = { startHear(c) }).start()
    }

    fun stop() {
        llama?.destroy(); whisper?.destroy(); proxy?.stop()
        llama = null; whisper = null; proxy = null; phase = Phase.Idle
    }
}
