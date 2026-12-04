package com.wquguru.cicada

import android.app.Activity
import android.graphics.Color
import android.graphics.Typeface
import android.os.Bundle
import android.view.Gravity
import android.view.View
import android.widget.Button
import android.widget.LinearLayout
import android.widget.ProgressBar
import android.widget.TextView
import java.util.Locale

/** The first-run screen: the phone's own models are fetched once, then everything works offline. */
class LocalModelsActivity : Activity() {
    private lateinit var title: TextView
    private lateinit var detail: TextView
    private lateinit var bar: ProgressBar
    private lateinit var retry: Button
    private var off: (() -> Unit)? = null
    private val ar by lazy { Locale.getDefault().language == "ar" || cicada.settings.uiLanguage.startsWith("ar") }

    private fun t(a: String, e: String) = if (ar) a else e

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        val gold = Color.parseColor("#D4AF37")
        val root = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL; gravity = Gravity.CENTER
            setBackgroundColor(Color.parseColor("#0B1530"))
            val pad = (28 * resources.displayMetrics.density).toInt(); setPadding(pad, pad, pad, pad)
            layoutDirection = if (ar) View.LAYOUT_DIRECTION_RTL else View.LAYOUT_DIRECTION_LTR
        }
        title = TextView(this).apply { setTextColor(gold); textSize = 24f; typeface = Typeface.DEFAULT_BOLD; gravity = Gravity.CENTER }
        detail = TextView(this).apply { setTextColor(Color.parseColor("#E8E2CF")); textSize = 15f; gravity = Gravity.CENTER; setPadding(0, 24, 0, 24) }
        bar = ProgressBar(this, null, android.R.attr.progressBarStyleHorizontal).apply { max = 1000; progressTintList = android.content.res.ColorStateList.valueOf(gold) }
        retry = Button(this).apply { text = t("حاول تاني", "Try again"); visibility = View.GONE; setOnClickListener { LocalModels.retry(this@LocalModelsActivity) } }
        root.addView(title); root.addView(detail); root.addView(bar, LinearLayout.LayoutParams(-1, -2)); root.addView(retry)
        setContentView(root)
        LocalModels.prepare(applicationContext)
    }

    override fun onResume() { super.onResume(); off = LocalModels.onChange { runOnUiThread(::render) }; render() }
    override fun onPause() { super.onPause(); off?.invoke() }

    private fun mb(b: Long) = "%d".format(b / 1_000_000)

    private fun render() {
        if (LocalModels.ready) { finish(); return }
        retry.visibility = if (LocalModels.phase == LocalModels.Phase.Failed) View.VISIBLE else View.GONE
        when (LocalModels.phase) {
            LocalModels.Phase.Download, LocalModels.Phase.Idle -> {
                title.text = t("بنجهّز الموديل على موبايلك", "Getting the model onto your phone")
                detail.text = t("مرة واحدة بس. بعد كده يشتغل من غير إنترنت ولا مفاتيح ولا دفع.\n${mb(LocalModels.doneBytes)} من ${mb(LocalModels.totalBytes)} ميجا",
                    "One time only. After this it works with no internet, no keys and no payment.\n${mb(LocalModels.doneBytes)} of ${mb(LocalModels.totalBytes)} MB")
                bar.progress = (LocalModels.doneBytes * 1000 / LocalModels.totalBytes).toInt()
            }
            LocalModels.Phase.Check -> { title.text = t("بنتأكد إن الملف سليم", "Checking the file"); detail.text = ""; bar.progress = 1000 }
            LocalModels.Phase.Load -> { title.text = t("بنحمّل الموديل في الذاكرة…", "Loading the model…"); detail.text = t("ثواني قليلة", "A few seconds"); bar.isIndeterminate = true }
            LocalModels.Phase.Failed -> { title.text = t("حصلت مشكلة", "Something went wrong"); detail.text = LocalModels.problem ?: ""; bar.isIndeterminate = false }
            else -> {}
        }
    }
}
