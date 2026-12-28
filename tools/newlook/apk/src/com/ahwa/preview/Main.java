package com.ahwa.preview;

import android.app.Activity;
import android.os.Build;
import android.os.Bundle;
import android.view.View;
import android.view.Window;
import android.view.WindowInsets;
import android.view.WindowManager;
import android.webkit.JavascriptInterface;
import android.webkit.WebSettings;
import android.webkit.WebView;
import android.webkit.WebViewClient;
import android.webkit.RenderProcessGoneDetail;
import android.webkit.ConsoleMessage;
import android.webkit.WebChromeClient;
import android.content.SharedPreferences;
import android.widget.ScrollView;
import android.widget.TextView;
import java.io.PrintWriter;
import java.io.StringWriter;

/** The new look of Board Battles, to try on a phone: everything is inside the app, nothing goes online. */
public class Main extends Activity {
    WebView web;
    volatile int cut;   // the camera notch, in web units

    public class Bridge { @JavascriptInterface public int cut() { return cut; } }

    SharedPreferences prefs; boolean light; String log = "";

    /** Something went wrong: say what, on the screen, so a screenshot is enough to find it. */
    void report(String what) {
        String web = "?";
        try { Object p = WebView.class.getMethod("getCurrentWebViewPackage").invoke(null); web = String.valueOf(p.getClass().getField("versionName").get(p)); } catch (Throwable e) { }
        TextView t = new TextView(this); t.setTextSize(12); t.setTextColor(0xFFFFFFFF); t.setPadding(60, 40, 60, 40); t.setTextIsSelectable(true);
        t.setText("Board Battles preview 1.1 - please send a screenshot of this page\n" + Build.MANUFACTURER + " " + Build.MODEL + " - Android " + Build.VERSION.RELEASE + " (" + Build.VERSION.SDK_INT + ") - WebView " + web + "\n\n" + what + "\n" + log);
        ScrollView v = new ScrollView(this); v.setBackgroundColor(0xFF04191A); v.addView(t); setContentView(v); web_dead();
    }
    void web_dead() { web = null; }
    static String trace(Throwable e) { StringWriter w = new StringWriter(); e.printStackTrace(new PrintWriter(w)); return w.toString(); }

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        prefs = getSharedPreferences("p", 0);
        final Thread.UncaughtExceptionHandler old = Thread.getDefaultUncaughtExceptionHandler();
        Thread.setDefaultUncaughtExceptionHandler(new Thread.UncaughtExceptionHandler() {
            public void uncaughtException(Thread t, Throwable e) { prefs.edit().putString("crash", trace(e)).commit(); if (old != null) old.uncaughtException(t, e); }
        });
        requestWindowFeature(Window.FEATURE_NO_TITLE);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON | WindowManager.LayoutParams.FLAG_FULLSCREEN);
        if (Build.VERSION.SDK_INT >= 28) try {
            WindowManager.LayoutParams p = getWindow().getAttributes();
            WindowManager.LayoutParams.class.getField("layoutInDisplayCutoutMode").setInt(p, 1);   // draw beside the notch
            getWindow().setAttributes(p);
        } catch (Exception e) { }
        String crash = prefs.getString("crash", null);
        light = prefs.getBoolean("light", false);
        if (crash != null) { prefs.edit().remove("crash").putBoolean("light", true).commit(); report(crash); return; }
        start();
        hide();
    }

    void start() { try { open(); } catch (Throwable e) { report(trace(e)); } }

    void open() {
        web = new WebView(this);
        web.setBackgroundColor(0xFF04191A);
        WebSettings s = web.getSettings();
        s.setJavaScriptEnabled(true); s.setDomStorageEnabled(true); s.setAllowFileAccess(true); s.setAllowFileAccessFromFileURLs(true); s.setTextZoom(100); s.setUseWideViewPort(true);
        web.setVerticalScrollBarEnabled(false); web.setHorizontalScrollBarEnabled(false); web.setOverScrollMode(View.OVER_SCROLL_NEVER);
        web.addJavascriptInterface(new Bridge(), "App");
        web.setOnLongClickListener(new View.OnLongClickListener() { public boolean onLongClick(View v) { return true; } });
        web.setHapticFeedbackEnabled(false);
        web.setOnApplyWindowInsetsListener(new View.OnApplyWindowInsetsListener() {
            public WindowInsets onApplyWindowInsets(View v, WindowInsets in) {
                if (Build.VERSION.SDK_INT >= 28) try {
                    Object c = WindowInsets.class.getMethod("getDisplayCutout").invoke(in);
                    if (c != null) {
                        int l = (Integer) c.getClass().getMethod("getSafeInsetLeft").invoke(c), r = (Integer) c.getClass().getMethod("getSafeInsetRight").invoke(c);
                        cut = Math.round(Math.max(l, r) / getResources().getDisplayMetrics().density);
                    }
                } catch (Exception e) { }
                return in;
            }
        });
        web.setWebChromeClient(new WebChromeClient() {
            @Override public boolean onConsoleMessage(ConsoleMessage m) { if (log.length() < 3000) log += m.message() + " (" + m.lineNumber() + ")\n"; return true; }
        });
        web.setWebViewClient(new WebViewClient() {
            // the page's own process died (memory or graphics): without this Android closes the whole app
            public boolean onRenderProcessGone(WebView v, RenderProcessGoneDetail d) {
                boolean crashed = d.didCrash();
                try { ((android.view.ViewGroup) v.getParent()).removeView(v); v.destroy(); } catch (Throwable e) { }
                if (!light) { light = true; prefs.edit().putBoolean("light", true).commit(); start(); }
                else report(crashed ? "The page's process crashed" : "The page's process was closed for memory");
                return true;
            }
        });
        if (light) web.setLayerType(View.LAYER_TYPE_SOFTWARE, null);
        setContentView(web);
        web.loadUrl("file:///android_asset/index.html" + (light ? "?light=1" : ""));
    }

    void hide() {
        getWindow().getDecorView().setSystemUiVisibility(View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY | View.SYSTEM_UI_FLAG_HIDE_NAVIGATION | View.SYSTEM_UI_FLAG_FULLSCREEN
            | View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION | View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN | View.SYSTEM_UI_FLAG_LAYOUT_STABLE);
    }
    @Override public void onWindowFocusChanged(boolean f) { super.onWindowFocusChanged(f); if (f) hide(); }
    long back;
    @Override public void onBackPressed() {
        long t = System.currentTimeMillis();
        if (t - back < 1500) { super.onBackPressed(); return; }
        back = t; if (web != null) web.evaluateJavascript("home()", null);
    }
    @Override protected void onPause() { super.onPause(); if (web != null) web.onPause(); }
    @Override protected void onResume() { super.onResume(); if (web != null) web.onResume(); hide(); }
}
