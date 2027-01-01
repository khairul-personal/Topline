package app.topline.phone;

import android.app.*;
import android.content.*;
import android.graphics.*;
import android.graphics.drawable.GradientDrawable;
import android.net.Uri;
import android.os.*;
import android.provider.Settings;
import android.view.*;
import android.widget.*;

/** The only screen: two switches that Android asks for, and samples to try. */
public class Setup extends Activity {
    private Island look;
    private LinearLayout steps;
    private float d;
    private final Handler main = new Handler(Looper.getMainLooper());

    private int dp(float v) { return Math.round(v * d); }

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        d = getResources().getDisplayMetrics().density;
        getWindow().setStatusBarColor(0xFF1C1C1E);
        getWindow().setNavigationBarColor(0xFF1C1C1E);
        LinearLayout all = new LinearLayout(this);
        all.setOrientation(LinearLayout.VERTICAL);
        all.setPadding(dp(20), dp(28), dp(20), dp(24));
        ScrollView scroll = new ScrollView(this);
        scroll.setBackgroundColor(0xFF1C1C1E);
        scroll.setFitsSystemWindows(true);
        scroll.addView(all);

        all.addView(text("Topline", 30, Color.WHITE, true));
        all.addView(text("Messages, calls and music at the top of your phone.", 15, Island.GREY, false));

        // a small picture of the top of the phone
        FrameLayout stage = new FrameLayout(this);
        GradientDrawable g = new GradientDrawable(GradientDrawable.Orientation.TL_BR, new int[]{0xFF5E5CE6, 0xFFFF9F0A});
        g.setCornerRadius(dp(20));
        stage.setBackground(g);
        stage.setClipToOutline(true);
        look = new Island(this, dp(36), new Island.Host() {
            @Override public void size(int w, int h, int x) { }
            @Override public void swiped() { rest(); }
            @Override public void outside() { }
            @Override public void reply(Island.Item i, String words) { }
            @Override public void clear() { rest(); }
            @Override public void pick(Island.Item i) { rest(); }
        }) { @Override int wide() { return getResources().getDisplayMetrics().widthPixels - dp(76); } };
        Signs signs = new Signs(this);
        Island.Status n = status();
        n.time = new java.text.SimpleDateFormat("h:mm", java.util.Locale.ENGLISH).format(new java.util.Date());
        n.mobile = 4; n.wifi = 4;
        signs.set(n);
        stage.addView(signs, new FrameLayout.LayoutParams(-1, dp(40)));
        stage.addView(look, new FrameLayout.LayoutParams(-1, -1));
        View camera = new View(this);
        camera.setBackground(box(Color.BLACK, 9));
        FrameLayout.LayoutParams hole = new FrameLayout.LayoutParams(dp(18), dp(18), Gravity.TOP | Gravity.CENTER_HORIZONTAL);
        hole.topMargin = dp(12);
        stage.addView(camera, hole);
        LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(-1, dp(170));
        p.topMargin = dp(20);
        all.addView(stage, p);

        LinearLayout tries = new LinearLayout(this);
        tries.addView(button("Message", v -> sample(false)), part());
        tries.addView(button("Call", v -> sample(true)), part());
        tries.addView(button("Battery", v -> { look.widgets(status()); later(); }), part());
        all.addView(tries, top(14));

        steps = new LinearLayout(this);
        steps.setOrientation(LinearLayout.VERTICAL);
        all.addView(steps, top(22));
        all.addView(text("Topline has no internet permission. Your messages and names are never saved. The problem log stays on this phone unless you share it.", 13, Island.GREY, false), top(20));
        setContentView(scroll);
        rest();
    }

    @Override protected void onResume() {
        super.onResume();
        steps.removeAllViews();
        boolean over = Settings.canDrawOverlays(this);
        String on = Settings.Secure.getString(getContentResolver(), "enabled_notification_listeners");
        boolean hears = on != null && on.contains(getPackageName() + "/");
        step("1", "Show on top of other apps", over, v -> go(new Intent(Settings.ACTION_MANAGE_OVERLAY_PERMISSION, Uri.parse("package:" + getPackageName()))));
        step("2", "Read notifications", hears, v -> go(new Intent(Settings.ACTION_NOTIFICATION_LISTENER_SETTINGS)));
        step("3", "Whole pill and lock screen", Screen.live != null, v -> go(new Intent(Settings.ACTION_ACCESSIBILITY_SETTINGS)));
        boolean black = getSharedPreferences("look", 0).getBoolean("black", false);
        LinearLayout r = new LinearLayout(this);
        r.setGravity(Gravity.CENTER_VERTICAL);
        r.setPadding(dp(16), dp(16), dp(16), dp(16));
        r.setBackground(box(0xFF2C2C2E, 16));
        r.addView(text("Pill colour", 16, Color.WHITE, true), new LinearLayout.LayoutParams(0, -2, 1));
        r.addView(text(black ? "Black, like iPhone" : "Opposite of theme", 15, Island.ORANGE, true));
        r.setOnClickListener(v -> { getSharedPreferences("look", 0).edit().putBoolean("black", !black).commit(); if (Listener.live != null) Listener.live.again(); recreate(); });
        steps.addView(r, top(10));
        LinearLayout apps = new LinearLayout(this);
        apps.setGravity(Gravity.CENTER_VERTICAL);
        apps.setPadding(dp(16), dp(16), dp(16), dp(16));
        apps.setBackground(box(0xFF2C2C2E, 16));
        int off = getSharedPreferences("apps", 0).getAll().size();
        apps.addView(text("Apps that open the pill", 16, Color.WHITE, true), new LinearLayout.LayoutParams(0, -2, 1));
        apps.addView(text(off == 0 ? "All" : off + " off", 15, Island.ORANGE, true));
        apps.setOnClickListener(v -> startActivity(new Intent(this, Apps.class)));
        steps.addView(apps, top(10));
        LinearLayout box = new LinearLayout(this);
        box.setOrientation(LinearLayout.VERTICAL);
        box.setPadding(dp(16), dp(16), dp(16), dp(16));
        box.setBackground(box(0xFF2C2C2E, 16));
        LinearLayout head = new LinearLayout(this);
        head.addView(text("Problem log", 16, Color.WHITE, true), new LinearLayout.LayoutParams(0, -2, 1));
        head.addView(text(Log.on() ? "On" : "Off", 15, Log.on() ? Island.GREEN : Island.ORANGE, true));
        head.setOnClickListener(v -> { Log.turn(!Log.on()); onResume(); });
        box.addView(head);
        box.addView(text(Log.count("CRASH") + " crashes, " + Log.count("HANG") + " hangs, " + (Log.count("SLOW") + Log.count("ERROR")) + " slow or failed, " + Log.count("REPORT") + " reported by you", 13, Island.GREY, false), top(6));
        LinearLayout keys = new LinearLayout(this);
        keys.addView(button("Report", v -> report()), part());
        keys.addView(button("Show", v -> new AlertDialog.Builder(this).setTitle("Problem log").setMessage(recent()).setPositiveButton("Close", null).show()), part());
        keys.addView(button("Share", v -> startActivity(Intent.createChooser(new Intent(Intent.ACTION_SEND).setType("text/plain").putExtra(Intent.EXTRA_SUBJECT, "Topline problem log").putExtra(Intent.EXTRA_TEXT, recent()), null))), part());
        keys.addView(button("Delete", v -> new AlertDialog.Builder(this).setMessage("Delete the problem log?").setNegativeButton("Keep", null).setPositiveButton("Delete", (x, y) -> { Log.clear(); onResume(); }).show()), part());
        box.addView(keys, top(12));
        steps.addView(box, top(10));
        if (over && hears) { steps.addView(text("Topline is on. Look at the top of your screen.", 15, Island.GREEN, true), top(14)); if (Listener.live != null) Listener.live.attach(); }
    }

    private static String recent() { String s = Log.all(); return s.isEmpty() ? "Nothing yet." : s.length() > 60000 ? s.substring(s.length() - 60000) : s; }

    /** The user saw something wrong: keep the state and, if they want, a few words. */
    private void report() {
        final String state = Listener.live == null ? "notifications not connected" : Listener.live.state();
        final EditText e = new EditText(this);
        e.setHint("What went wrong?");
        new AlertDialog.Builder(this).setTitle("Report a problem").setMessage("Your words and the last steps are kept on this phone.").setView(e).setNegativeButton("Cancel", null)
            .setPositiveButton("Save", (x, y) -> { Log.add("REPORT " + e.getText().toString().replace((char) 10, (char) 32) + "\n    " + state); main.postDelayed(() -> { if (!isFinishing()) onResume(); }, 300); }).show();
    }

    private void go(Intent i) { try { startActivity(i); } catch (ActivityNotFoundException e) { startActivity(new Intent(Settings.ACTION_SETTINGS)); } }

    private void step(String n, String what, boolean on, View.OnClickListener tap) {
        LinearLayout r = new LinearLayout(this);
        r.setGravity(Gravity.CENTER_VERTICAL);
        r.setPadding(dp(16), dp(16), dp(16), dp(16));
        r.setBackground(box(0xFF2C2C2E, 16));
        r.addView(text(n, 17, Island.ORANGE, true), new LinearLayout.LayoutParams(dp(28), -2));
        r.addView(text(what, 16, Color.WHITE, true), new LinearLayout.LayoutParams(0, -2, 1));
        r.addView(text(on ? "On" : "Turn on", 15, on ? Island.GREEN : Island.ORANGE, true));
        r.setOnClickListener(tap);
        steps.addView(r, top(10));
    }

    private void sample(boolean call) {
        Island.Item i = new Island.Item();
        i.key = "sample"; i.app = "WhatsApp"; i.title = "Topline";
        i.picture = getDrawable(R.mipmap.ic);
        if (call) { PendingIntent none = PendingIntent.getBroadcast(this, 0, new Intent("app.topline.none").setPackage(getPackageName()), PendingIntent.FLAG_IMMUTABLE); i.answer = none; i.decline = none; look.ringing(i, this::rest, this::rest); }
        else { i.text = "This is how a new message looks"; look.message(i, v -> rest()); }
        if (Listener.live != null) Listener.live.sample(i);
        later();
    }

    private final Runnable rest = this::rest;
    private void later() { main.removeCallbacks(rest); main.postDelayed(rest, 5000); }
    private void rest() { look.closed(status(), null, null, null, v -> { look.widgets(status()); later(); }, null); }
    private Island.Status status() { Island.Status s = new Island.Status(); s.battery = level(); return s; }
    private int level() { return ((BatteryManager) getSystemService(BATTERY_SERVICE)).getIntProperty(BatteryManager.BATTERY_PROPERTY_CAPACITY); }

    private LinearLayout.LayoutParams top(float m) { LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(-1, -2); p.topMargin = dp(m); return p; }
    private LinearLayout.LayoutParams part() { LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(0, dp(42), 1); p.setMargins(dp(4), 0, dp(4), 0); return p; }
    private GradientDrawable box(int colour, float corner) { GradientDrawable g = new GradientDrawable(); g.setColor(colour); g.setCornerRadius(dp(corner)); return g; }
    private TextView button(String s, View.OnClickListener tap) { TextView t = text(s, 14, Color.WHITE, true); t.setGravity(Gravity.CENTER); t.setBackground(box(0xFF3A3A3C, 21)); t.setOnClickListener(tap); return t; }
    private TextView text(String s, float size, int colour, boolean bold) { TextView t = new TextView(this); t.setText(s); t.setTextSize(size); t.setTextColor(colour); t.setTypeface(Signs.face(bold ? 600 : 400)); return t; }
}
