package app.topline.phone;

import android.app.*;
import android.content.*;
import android.os.*;
import java.io.*;
import java.nio.charset.StandardCharsets;
import java.text.SimpleDateFormat;
import java.util.*;
import java.util.concurrent.*;

/**
 * The problem log: crashes, hangs, slow movements and what Topline was doing. It stays in the app's own folder.
 * Never names, numbers, titles or the text of messages.
 */
public class Log extends Application {
    private static final int MOST = 200000;
    private static final ExecutorService pen = Executors.newSingleThreadExecutor(r -> { Thread t = new Thread(r, "log"); t.setPriority(Thread.MIN_PRIORITY); return t; });
    private static File file;
    private static volatile boolean on;
    private static SharedPreferences prefs;

    @Override public void onCreate() {
        super.onCreate();
        file = new File(getFilesDir(), "log.txt");
        prefs = getSharedPreferences("log", 0);
        on = prefs.getBoolean("on", true);
        final Thread.UncaughtExceptionHandler before = Thread.getDefaultUncaughtExceptionHandler();
        Thread.setDefaultUncaughtExceptionHandler((t, e) -> {
            if (on) try { StringWriter s = new StringWriter(); e.printStackTrace(new PrintWriter(s)); write("CRASH in " + t.getName() + "\n" + s); } catch (Throwable x) { }
            if (before != null) before.uncaughtException(t, e);
        });
        add("--- start, version " + version(this) + ", " + Build.MANUFACTURER + " " + Build.MODEL + ", Android " + Build.VERSION.RELEASE + ", phone on for " + SystemClock.elapsedRealtime() / 60000 + " min");
        pen.execute(this::past);
    }

    static String version(Context c) { try { return c.getPackageManager().getPackageInfo(c.getPackageName(), 0).versionName; } catch (Exception e) { return "?"; } }
    static boolean on() { return on; }
    static void turn(boolean yes) { if (!yes) add("log turned off"); on = yes; prefs.edit().putBoolean("on", yes).apply(); if (yes) add("log turned on"); }

    static void add(final String what) { if (!on) return; final long at = System.currentTimeMillis(); pen.execute(() -> write(at, what)); }
    static void error(String where, Throwable e) { StackTraceElement[] s = e.getStackTrace(); add("ERROR " + where + ": " + e.getClass().getSimpleName() + (s.length > 0 ? " at " + s[0] : "")); }

    private static void write(String what) { write(System.currentTimeMillis(), what); }
    private static synchronized void write(long at, String what) {
        try {
            if (file.length() > MOST) { String s = all(); s = s.substring(s.length() / 2); try (FileOutputStream f = new FileOutputStream(file)) { f.write(s.substring(s.indexOf('\n') + 1).getBytes(StandardCharsets.UTF_8)); } }
            try (FileOutputStream f = new FileOutputStream(file, true)) { f.write((new SimpleDateFormat("MM-dd HH:mm:ss.SSS", Locale.ENGLISH).format(new Date(at)) + "  " + what + "\n").getBytes(StandardCharsets.UTF_8)); }
        } catch (Exception e) { }
    }

    static synchronized String all() {
        try (FileInputStream f = new FileInputStream(file)) { ByteArrayOutputStream b = new ByteArrayOutputStream(); byte[] x = new byte[8192]; for (int n; (n = f.read(x)) > 0; ) b.write(x, 0, n); return new String(b.toByteArray(), StandardCharsets.UTF_8); }
        catch (Exception e) { return ""; }
    }
    static synchronized void clear() { file.delete(); }
    static int count(String word) { int n = 0; for (String l : all().split("\n")) if (l.contains("  " + word)) n++; return n; }

    /** Android remembers why an app ended: hangs, crashes, no memory left. Asked once at every start, so watching costs nothing. */
    private void past() {
        if (Build.VERSION.SDK_INT < 30 || !on) return;
        try {
            long seen = prefs.getLong("seen", 0), newest = seen;
            List<ApplicationExitInfo> list = getSystemService(ActivityManager.class).getHistoricalProcessExitReasons(getPackageName(), 0, 8);
            Collections.reverse(list);
            for (ApplicationExitInfo i : list) {
                if (i.getTimestamp() <= seen) continue;
                newest = Math.max(newest, i.getTimestamp());
                int r = i.getReason();
                String why = r == ApplicationExitInfo.REASON_ANR ? "HANG: Android closed it because it did not answer" : r == ApplicationExitInfo.REASON_CRASH ? "ended by a crash" : r == ApplicationExitInfo.REASON_CRASH_NATIVE ? "CRASH in Android's own code"
                    : r == ApplicationExitInfo.REASON_LOW_MEMORY ? "ended: the phone had no memory left" : r == ApplicationExitInfo.REASON_USER_REQUESTED ? "ended by the user or an update" : "ended, reason " + r;
                write(i.getTimestamp(), why + ", memory " + i.getPss() / 1024 + " MB");
                if (r == ApplicationExitInfo.REASON_ANR) try (BufferedReader b = new BufferedReader(new InputStreamReader(i.getTraceInputStream()))) { // where it stood still
                    StringBuilder s = new StringBuilder();
                    boolean main = false;
                    for (String l; (l = b.readLine()) != null && s.length() < 5000; ) { if (l.startsWith("\"main\"")) main = true; if (main && l.isEmpty()) break; if (main) s.append("    ").append(l.trim()).append('\n'); }
                    write(i.getTimestamp(), "where it hung\n" + s);
                }
            }
            prefs.edit().putLong("seen", newest).apply();
        } catch (Exception e) { }
    }
}