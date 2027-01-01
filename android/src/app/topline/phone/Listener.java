package app.topline.phone;

import android.app.*;
import android.content.*;
import android.content.pm.PackageManager;
import android.content.res.Configuration;
import android.database.ContentObserver;
import android.graphics.PixelFormat;
import android.graphics.drawable.*;
import android.hardware.camera2.CameraManager;
import android.media.*;
import android.media.session.*;
import android.net.*;
import android.net.wifi.WifiManager;
import android.os.*;
import android.provider.Settings;
import android.service.notification.*;
import android.telephony.*;
import android.text.format.DateFormat;
import android.view.*;
import java.util.*;
import java.util.regex.Pattern;

/** Hears about messages, calls and music from Android and keeps the island on the screen. Nothing of it is stored or sent; the problem log only notes what the island did. */
public class Listener extends NotificationListenerService implements Island.Host {
    static Listener live;

    private static final Pattern YES = Pattern.compile("^(answer|accept|receive|pick up|গ্রহণ|রিসিভ|উত্তর).*", Pattern.CASE_INSENSITIVE | Pattern.UNICODE_CASE);
    private static final Pattern NO = Pattern.compile("^(decline|reject|dismiss|প্রত্যাখ্যান|বাতিল|কাটুন).*", Pattern.CASE_INSENSITIVE | Pattern.UNICODE_CASE);
    private static final Pattern END = Pattern.compile("^(hang ?up|end|leave|disconnect|কল শেষ|শেষ).*", Pattern.CASE_INSENSITIVE | Pattern.UNICODE_CASE);

    private final Handler main = new Handler(Looper.getMainLooper());
    private WindowManager windows;
    private WindowManager.LayoutParams place;
    private Island island;
    private Signs signs;
    private View feeler; // one empty point below the phone's bar that hears when the bar is hidden
    private WindowManager ground;
    private final Map<String, Island.Item> calls = new LinkedHashMap<>();
    private final Map<String, String> last = new HashMap<>();
    private final Map<MediaController, MediaController.Callback> players = new HashMap<>();
    private final Map<String, Island.Item> lives = new LinkedHashMap<>(); // timer, stopwatch, recorder
    private Island.Item message, writing; // writing: the message that gets a reply now
    private Island.Flash flash;
    private Island.Tune tune;
    private final Island.Status now = new Island.Status();
    private boolean open, other, wideScreen, connected; // other: the circle was opened, not the pill
    private String shown = "";

    // ---- beginning and end ----

    @Override public void onListenerConnected() {
        live = this;
        connected = true;
        Log.add("notifications connected");
        windows = (WindowManager) getSystemService(WINDOW_SERVICE);
        registerReceiver(power, new IntentFilter(Intent.ACTION_BATTERY_CHANGED));
        IntentFilter day = new IntentFilter(Intent.ACTION_TIME_TICK);
        day.addAction(Intent.ACTION_TIMEZONE_CHANGED);
        day.addAction(Intent.ACTION_DATE_CHANGED);
        day.addAction(Intent.ACTION_TIME_CHANGED);
        day.addAction(Intent.ACTION_SCREEN_OFF);
        day.addAction(Intent.ACTION_SCREEN_ON);
        day.addAction(Intent.ACTION_USER_PRESENT);
        registerReceiver(time, day);
        registerReceiver(strength, new IntentFilter(WifiManager.RSSI_CHANGED_ACTION));
        try { getContentResolver().registerContentObserver(Settings.Secure.getUriFor("icon_blacklist"), false, hidden); } catch (Exception e) { }
        hidden.onChange(true);
        try { ((ConnectivityManager) getSystemService(CONNECTIVITY_SERVICE)).registerNetworkCallback(new NetworkRequest.Builder().addTransportType(NetworkCapabilities.TRANSPORT_WIFI).build(), wifi, main); } catch (Exception e) { }
        try { ((TelephonyManager) getSystemService(TELEPHONY_SERVICE)).listen(mobile, PhoneStateListener.LISTEN_SIGNAL_STRENGTHS); } catch (Exception e) { }
        try {
            MediaSessionManager m = (MediaSessionManager) getSystemService(MEDIA_SESSION_SERVICE);
            ComponentName me = new ComponentName(this, Listener.class);
            m.addOnActiveSessionsChangedListener(sessions, me, main);
            sessions.onActiveSessionsChanged(m.getActiveSessions(me));
        } catch (Exception e) { }
        try { for (StatusBarNotification n : getActiveNotifications()) if (isCall(n.getNotification())) calls.put(n.getKey(), read(n)); else if (isLive(n)) lives.put(n.getKey(), read(n)); } catch (Exception e) { }
        ringer = -1;
        registerReceiver(sound, new IntentFilter(AudioManager.RINGER_MODE_CHANGED_ACTION));
        ears = null;
        try { ((AudioManager) getSystemService(AUDIO_SERVICE)).registerAudioDeviceCallback(devices, main); } catch (Exception e) { }
        lamps.clear();
        try { ((CameraManager) getSystemService(CAMERA_SERVICE)).registerTorchCallback(torch, main); } catch (Exception e) { }
        count();
        attach();
    }

    @Override public void onListenerDisconnected() { stop(); try { requestRebind(new ComponentName(this, Listener.class)); } catch (Exception e) { } }
    @Override public void onDestroy() { stop(); super.onDestroy(); }

    private void stop() {
        if (!connected) return;
        connected = false;
        Log.add("notifications disconnected");
        live = null;
        main.removeCallbacksAndMessages(null);
        dark();
        try { unregisterReceiver(power); unregisterReceiver(time); unregisterReceiver(strength); unregisterReceiver(sound); } catch (Exception e) { }
        try { ((AudioManager) getSystemService(AUDIO_SERVICE)).unregisterAudioDeviceCallback(devices); } catch (Exception e) { }
        try { ((CameraManager) getSystemService(CAMERA_SERVICE)).unregisterTorchCallback(torch); } catch (Exception e) { }
        getContentResolver().unregisterContentObserver(hidden);
        try { ((ConnectivityManager) getSystemService(CONNECTIVITY_SERVICE)).unregisterNetworkCallback(wifi); } catch (Exception e) { }
        try { ((TelephonyManager) getSystemService(TELEPHONY_SERVICE)).listen(mobile, PhoneStateListener.LISTEN_NONE); } catch (Exception e) { }
        try { ((MediaSessionManager) getSystemService(MEDIA_SESSION_SERVICE)).removeOnActiveSessionsChangedListener(sessions); } catch (Exception e) { }
        for (Map.Entry<MediaController, MediaController.Callback> p : players.entrySet()) p.getKey().unregisterCallback(p.getValue());
        players.clear();
        detach();
    }

    /** Puts the island on the screen as soon as Android allows it. */
    void attach() {
        if (!connected || island != null) return;
        final boolean above = Screen.live != null;
        final Context home = above ? Screen.live : this; // the window belongs to whoever may place it
        final int kind = above ? WindowManager.LayoutParams.TYPE_ACCESSIBILITY_OVERLAY : WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY;
        windows = (WindowManager) home.getSystemService(WINDOW_SERVICE);
        if (!above && !Settings.canDrawOverlays(this)) { main.postDelayed(this::attach, 2000); return; }
        if (now.full) try { // first, so that the open island lies over them
            WindowManager.LayoutParams p = new WindowManager.LayoutParams(-1, bar(this), kind,
                (above ? WindowManager.LayoutParams.FLAG_NOT_TOUCHABLE : 0) | WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE | WindowManager.LayoutParams.FLAG_NOT_TOUCH_MODAL | WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN
                | WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS | WindowManager.LayoutParams.FLAG_HARDWARE_ACCELERATED, PixelFormat.TRANSLUCENT);
            p.gravity = Gravity.TOP;
            p.setTitle("Topline signs");
            if (Build.VERSION.SDK_INT >= 30) { p.layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_ALWAYS; p.setFitInsetsTypes(0); }
            else if (Build.VERSION.SDK_INT >= 28) p.layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES;
            signs = new Signs(home);
            windows.addView(signs, p);
        } catch (Exception e) { signs = null; }
        if (above && signs != null && Build.VERSION.SDK_INT >= 30 && Settings.canDrawOverlays(this)) try {
            WindowManager.LayoutParams p = new WindowManager.LayoutParams(1, 1, WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY, WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE
                | WindowManager.LayoutParams.FLAG_NOT_TOUCHABLE | WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN | WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS, PixelFormat.TRANSLUCENT);
            p.gravity = Gravity.TOP | Gravity.START;
            p.setTitle("Topline feeler");
            p.setFitInsetsTypes(0);
            feeler = new View(this);
            feeler.setOnApplyWindowInsetsListener((v, i) -> { if (signs != null) signs.hide(!i.isVisible(WindowInsets.Type.statusBars()) && !locked()); return i; });
            ground = (WindowManager) getSystemService(WINDOW_SERVICE);
            ground.addView(feeler, p);
        } catch (Exception e) { feeler = null; }
        island = new Island(home, bar(this), this);
        android.graphics.Rect eye = eye();
        if (eye != null) { int x = eye.centerX() - getResources().getDisplayMetrics().widthPixels / 2; island.cam = Math.abs(x) < island.dp(12) ? 0 : x; if (signs != null && island.cam != 0) signs.eye = eye; }
        Log.add("camera " + (eye == null ? "not known" : eye.toShortString() + (island.cam == 0 ? ", in the middle" : ", aside")));
        place = new WindowManager.LayoutParams(1, 1, kind,
            WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE | WindowManager.LayoutParams.FLAG_NOT_TOUCH_MODAL | WindowManager.LayoutParams.FLAG_LAYOUT_IN_SCREEN
            | WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS | WindowManager.LayoutParams.FLAG_WATCH_OUTSIDE_TOUCH | WindowManager.LayoutParams.FLAG_HARDWARE_ACCELERATED, PixelFormat.TRANSLUCENT);
        place.gravity = Gravity.TOP | Gravity.CENTER_HORIZONTAL;
        place.setTitle("Topline");
        if (Build.VERSION.SDK_INT >= 30) { place.layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_ALWAYS; place.setFitInsetsTypes(0); }
        else if (Build.VERSION.SDK_INT >= 28) place.layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES;
        try { windows.addView(island, place); } catch (Exception e) { Log.error("window", e); detach(); main.postDelayed(this::attach, 5000); return; }
        shown = "";
        draw();
    }

    /** Starts anew: another place or another colour. */
    void again() { detach(); attach(); }
    void leave() { detach(); }

    /** Where the front camera is, when Android knows it. */
    @SuppressWarnings("deprecation")
    private android.graphics.Rect eye() {
        if (Build.VERSION.SDK_INT < 29) return null;
        try { DisplayCutout c = ((WindowManager) getSystemService(WINDOW_SERVICE)).getDefaultDisplay().getCutout(); return c == null || c.getBoundingRectTop().isEmpty() ? null : c.getBoundingRectTop(); } catch (Exception e) { return null; }
    }

    private boolean locked() { return ((KeyguardManager) getSystemService(KEYGUARD_SERVICE)).isKeyguardLocked(); }

    private void detach() {
        if (feeler != null) try { ground.removeViewImmediate(feeler); } catch (Exception e) { }
        feeler = null;
        if (signs != null) try { windows.removeViewImmediate(signs); } catch (Exception e) { }
        signs = null;
        if (island != null) try { windows.removeViewImmediate(island); } catch (Exception e) { }
        island = null;
    }

    static int bar(Context c) {
        int id = c.getResources().getIdentifier("status_bar_height", "dimen", "android");
        float d = c.getResources().getDisplayMetrics().density;
        return Math.min(Math.round(52 * d), Math.max(Math.round(26 * d), id > 0 ? c.getResources().getDimensionPixelSize(id) : 0));
    }

    @Override public void onConfigurationChanged(Configuration c) {
        wideScreen = c.orientation == Configuration.ORIENTATION_LANDSCAPE;
        if (island != null) { detach(); attach(); }
    }

    // ---- the window ----

    @Override public void size(int w, int h, int x) {
        if (island == null || (place.width == w && place.height == h && place.x == x)) return;
        place.x = x;
        place.width = w;
        place.height = h;
        try { windows.updateViewLayout(island, place); } catch (Exception e) { }
    }

    @Override public void swiped() { message = null; writing = null; flash = null; open = false; draw(); }
    @Override public void reply(Island.Item i, String words) {
        if (words == null) { writing = i; message = null; open = false; draw(); return; }
        writing = null;
        boolean sent = false;
        try {
            Bundle b = new Bundle();
            for (RemoteInput r : i.words) b.putCharSequence(r.getResultKey(), words);
            Intent t = new Intent().addFlags(Intent.FLAG_RECEIVER_FOREGROUND);
            RemoteInput.addResultsToIntent(i.words, t, b);
            i.reply.send(this, 0, t);
            sent = true;
        } catch (PendingIntent.CanceledException e) { Log.error("reply", e); }
        Log.add(sent ? "reply sent" : "reply not sent");
        flash(new Island.Flash(R.drawable.bell, sent ? "Reply" : "Not sent", sent ? "Sent" : "Open app", sent ? Island.GREEN : Island.RED));
    }
    /** The keyboard only comes to a window that can have the focus. */
    private void focus(boolean on) {
        int f = on ? place.flags & ~WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE : place.flags | WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE;
        if (f == place.flags) return;
        place.flags = f;
        try { windows.updateViewLayout(island, place); } catch (Exception e) { }
    }
    @Override public void clear() { cancelAllNotifications(); open = false; draw(); }
    @Override public void pick(Island.Item i) { send(i.open); if (i.open != null) cancelNotification(i.key); open = false; draw(); }
    @Override public void outside() { if (open) { open = false; draw(); } } // while writing, the keyboard is outside too

    private final Runnable shut = () -> { message = null; open = false; draw(); };

    private void stay(long ms) { main.removeCallbacks(shut); main.postDelayed(shut, ms); }

    /** Shows the most important thing. */
    void draw() {
        long t = SystemClock.uptimeMillis();
        paint();
        t = SystemClock.uptimeMillis() - t;
        if (t > 150) Log.add("HANG: drawing took " + t + " ms");
    }

    private void open(boolean second) { open = true; other = second; gather(); stay(now.notes.isEmpty() ? 7000 : 12000); draw(); }

    private String did = "";
    private void note(String s) { if (!s.equals(did)) { did = s; Log.add(s); } }

    /** Everything that helps to find a problem, without anything private. */
    String state() {
        return "island " + (island != null) + ", signs " + (signs != null) + ", above the bar " + (Screen.live != null) + ", own signs " + now.full + ", locked " + locked() + ", wide " + wideScreen + ", dark " + Signs.dark(this) + ", open " + open
            + ", calls " + calls.size() + ", call screen in front " + front + ", timers " + lives.size() + ", music " + (tune != null) + ", message " + (message != null) + ", writing " + (writing != null) + ", battery " + now.battery
            + ", memory " + (Runtime.getRuntime().totalMemory() - Runtime.getRuntime().freeMemory()) / 1048576 + " MB, last: " + did;
    }
    @Override protected void dump(java.io.FileDescriptor f, java.io.PrintWriter w, String[] a) { w.println(state()); w.println(Log.all()); } // adb shell dumpsys activity service app.topline.phone/.Listener

    private void paint() {
        if (island == null) return;
        Island.Item ring = null, call = null, live = null;
        for (Island.Item c : calls.values()) if (c.rings()) ring = c; else call = c;
        for (Island.Item l : lives.values()) live = l;
        wake(ring != null);
        boolean busy = !calls.isEmpty() || SystemClock.elapsedRealtime() < answered;
        if (!busy) front = seen = false;
        if (Screen.live != null) { Screen.live.listen(busy); if (front && !open) call = null; } // the call screen is open: nothing to add
        boolean music = tune != null && (tune.playing || open);
        boolean pair = (call != null ? 1 : 0) + (live != null ? 1 : 0) + (music ? 1 : 0) > 1;
        final boolean two = pair && !open;
        now.before = open || (call == null && live == null && !music) ? 0 : two ? 68 : 86;
        now.after = two ? 106 : now.before;
        if (!open || !pair) other = false;
        final boolean song = other && !(call != null && live != null); // the circle holds the music
        if (other && !song) call = null;
        boolean idle = ring == null && message == null && writing == null && flash == null && !open;
        focus(writing != null && ring == null);
        island.setVisibility(wideScreen && idle ? View.GONE : View.VISIBLE); // out of the way of videos and games
        now.time = new java.text.SimpleDateFormat(DateFormat.is24HourFormat(this) ? "H:mm" : "h:mm", Locale.ENGLISH).format(new Date());
        now.locked = locked();
        if (now.locked) now.time = ""; // the lock screen has its own clock, and the SIM name is there
        if (signs != null) { signs.setVisibility(wideScreen ? View.GONE : View.VISIBLE); signs.set(now); }
        StringBuilder more = new StringBuilder(now.battery + "," + now.charging + "," + Calendar.getInstance().get(Calendar.DAY_OF_YEAR));
        if (!open) more.setLength(0);
        if (open) for (Island.Item n : now.notes) more.append(n.key).append(n.title).append(n.text);
        String key = ring != null ? "r" + ring.key + ring.title : writing != null ? "w" + writing.key : message != null ? "m" + System.identityHashCode(message) : flash != null && !open ? "f" + System.identityHashCode(flash)
            : (open ? "o" : "c") + other + (!two ? "" : call != null && live != null ? "+" + live.key : "+" + tune.title + (tune.art != null)) + (call != null ? "k" + call.key + call.since + call.names : live != null ? "l" + live.key + live.since + live.down + live.names : music ? "t" + tune.title + tune.artist + tune.playing + tune.length + (tune.art != null) : "") + more;
        if (key.equals(shown)) return;
        shown = key;
        note("shows " + (ring != null ? "ringing, " + ring.from : writing != null ? "writing" : message != null ? "message" : flash != null && !open ? "alert" : (open ? "open" : "closed") + (two ? ", two at once" : "") + (call != null ? " with a call, " + call.from + (call.since > 0 ? ", counting" : "") : live != null ? " with a timer" : music ? " with music" : "")));
        final Island.Item r = ring, c = call != null ? call : live, m = message;
        if (r != null) island.ringing(r, () -> answer(r), () -> { Log.add("decline pressed"); send(r.decline); calls.remove(r.key); draw(); });
        else if (writing != null) island.writing(writing);
        else if (m != null) island.message(m, v -> { send(m.open); if (m.open != null) cancelNotification(m.key); message = null; draw(); });
        else if (flash != null && !open) island.flash(flash);
        else if (!open) island.closed(now, music ? tune : null, call, live, v -> open(false), v -> open(true));
        else if (c != null && !song) island.talking(c, p -> { send(p); stay(4000); }, v -> { send(c.open); open = false; draw(); });
        else if (music) island.music(tune, now);
        else island.widgets(now);
    }

    private static final Pattern CALLING = Pattern.compile("voip|incall|callactivity|callscreen", Pattern.CASE_INSENSITIVE);
    private final Set<String> screens = new HashSet<>(Arrays.asList("com.whatsapp", "com.whatsapp.w4b")); // apps with a call screen of their own
    private boolean front, seen; // the call screen is open; it was open during this call
    private long answered;

    private void answer(Island.Item r) {
        answered = SystemClock.elapsedRealtime() + 15000;
        Log.add("answer pressed");
        send(r.answer);
        calls.remove(r.key);
        draw();
        main.postDelayed(() -> { // most apps open their call screen themselves
            if (seen || locked() || Screen.live == null) return;
            for (Island.Item c : calls.values()) if (!c.rings() && c.from.equals(r.from)) { send(c.open); return; }
        }, 1800);
        main.postDelayed(this::draw, 15500);
    }

    /** During a call only: another window came to the front. */
    void window(String from, String name) {
        String caller = "";
        for (Island.Item c : calls.values()) caller = c.from;
        if (CALLING.matcher(name).find()) { screens.add(from); front = seen = true; }
        else if (from.equals(caller)) { if (name.startsWith("android.")) return; front = !screens.contains(from); if (front) seen = true; }
        else {
            String keys = Settings.Secure.getString(getContentResolver(), Settings.Secure.DEFAULT_INPUT_METHOD);
            if (from.isEmpty() || from.equals("android") || from.equals("com.android.systemui") || from.equals(getPackageName()) || keys != null && keys.startsWith(from + "/")) return;
            front = false;
        }
        draw();
    }

    private PowerManager.WakeLock light;
    private boolean ending;
    private final Runnable dark = () -> dark();
    private void dark() { ending = false; try { if (light != null && light.isHeld()) light.release(); } catch (Exception e) { } light = null; }
    /** Somebody calls while the screen is off: light it, and let it go dark again afterwards. */
    @SuppressWarnings("deprecation")
    private void wake(boolean rings) {
        try {
            if (rings) main.removeCallbacks(dark);
            if (rings && light == null) {
                light = ((PowerManager) getSystemService(POWER_SERVICE)).newWakeLock(PowerManager.SCREEN_BRIGHT_WAKE_LOCK | PowerManager.ACQUIRE_CAUSES_WAKEUP, "topline:call");
                light.acquire(60000);
            } else if (!rings && light != null && !ending) { ending = true; main.postDelayed(dark, 6000); } // the call screen needs a moment to come up
            if (rings) ending = false;
        } catch (Exception e) { }
    }

    private final Runnable over = () -> { flash = null; draw(); };
    private void flash(Island.Flash f) { flash = f; main.removeCallbacks(over); main.postDelayed(over, f.big ? 3200 : 2600); draw(); }

    private void send(PendingIntent p) { if (p != null) try { p.send(); } catch (PendingIntent.CanceledException e) { Log.error("button", e); } }

    void sample(Island.Item i) { if (i.rings()) { calls.put(i.key, i); main.postDelayed(() -> { calls.remove(i.key); draw(); }, 6000); } else { message = i; stay(5000); } draw(); }

    // ---- messages and calls ----

    private static boolean isCall(Notification n) { return Notification.CATEGORY_CALL.equals(n.category) || n.extras.containsKey("android.callType"); }

    /** Timers, stopwatches and recorders that show a running time. */
    private static boolean isLive(StatusBarNotification s) {
        Notification n = s.getNotification();
        String who = s.getPackageName().toLowerCase(Locale.ROOT);
        return s.isOngoing() && n.when > 0 && n.extras.getBoolean(Notification.EXTRA_SHOW_CHRONOMETER)
            && ("stopwatch".equals(n.category) || Notification.CATEGORY_ALARM.equals(n.category) || who.contains("clock") || who.contains("record") || who.contains("timer"));
    }

    private Island.Item read(StatusBarNotification s) {
        Notification n = s.getNotification();
        Bundle x = n.extras;
        Island.Item i = new Island.Item();
        i.key = s.getKey();
        i.from = s.getPackageName();
        i.title = plain(x.getCharSequence(Notification.EXTRA_TITLE));
        i.text = plain(x.getCharSequence(Notification.EXTRA_TEXT)).replace('\n', ' ');
        i.open = n.contentIntent;
        PackageManager pm = getPackageManager();
        try { i.app = pm.getApplicationLabel(pm.getApplicationInfo(s.getPackageName(), 0)).toString(); } catch (Exception e) { }
        try { Icon big = n.getLargeIcon(); if (big != null) i.picture = big.loadDrawable(this); } catch (Exception e) { }
        if (i.picture == null) try { i.picture = pm.getApplicationIcon(s.getPackageName()); } catch (Exception e) { }
        if (isLive(s)) {
            i.since = n.when;
            i.down = n.extras.getBoolean(Notification.EXTRA_CHRONOMETER_COUNT_DOWN);
            if (n.actions != null) for (Notification.Action a : n.actions) if (a.actionIntent != null && a.title != null) { i.names.add(plain(a.title)); i.others.add(a.actionIntent); }
        }
        if (!isCall(n) && n.actions != null && !locked()) for (Notification.Action a : n.actions) { // a reply that can be typed
            RemoteInput[] w = a.getRemoteInputs();
            if (i.reply != null || a.actionIntent == null || w == null) continue;
            for (RemoteInput r : w) if (r.getAllowFreeFormInput()) { i.reply = a.actionIntent; i.words = w; }
        }
        if (isCall(n)) {
            i.video = (i.text + i.title).toLowerCase(Locale.ROOT).contains("video");
            i.since = n.extras.getBoolean(Notification.EXTRA_SHOW_CHRONOMETER) && n.when > 0 && n.when <= System.currentTimeMillis() ? n.when : 0; // 0: nobody has answered yet, or the app does not say
            if (n.actions != null) for (Notification.Action a : n.actions) {
                String t = plain(a.title);
                if (a.actionIntent == null || t.isEmpty()) continue;
                if (YES.matcher(t).matches()) { if (i.answer == null) i.answer = a.actionIntent; }
                else if (NO.matcher(t).matches()) i.decline = a.actionIntent;
                else if (END.matcher(t).matches()) i.hang = a.actionIntent;
                else { i.names.add(t); i.others.add(a.actionIntent); }
            }
            PendingIntent p = x.getParcelable("android.answerIntent");
            if (p != null) i.answer = p;
            p = x.getParcelable("android.declineIntent");
            if (p != null) i.decline = p;
            p = x.getParcelable("android.hangUpIntent");
            if (p != null) i.hang = p;
            if (x.getInt("android.callType") == 2) i.answer = null;
        }
        return i;
    }

    private static String plain(CharSequence s) { return s == null ? "" : s.toString().replaceAll("[\\p{Cf}&&[^\u200D\u200C]]", "").trim(); } // joiners stay: Bangla and emoji need them

    /** The notifications that are waiting, newest first. */
    private void gather() {
        List<StatusBarNotification> all = new ArrayList<>();
        try {
            RankingMap ranks = getCurrentRanking();
            for (StatusBarNotification s : getActiveNotifications()) {
                Ranking r = new Ranking();
                if (!s.isClearable() || isCall(s.getNotification()) || (s.getNotification().flags & Notification.FLAG_GROUP_SUMMARY) != 0 || s.getPackageName().equals(getPackageName())) continue;
                if (ranks.getRanking(s.getKey(), r) && r.getImportance() <= NotificationManager.IMPORTANCE_MIN) continue;
                all.add(s);
            }
        } catch (Exception e) { }
        if (locked()) all.clear(); // nobody else reads them
        Collections.sort(all, (a, b) -> Long.compare(b.getPostTime(), a.getPostTime()));
        now.notes = new ArrayList<>();
        for (StatusBarNotification s : all) { Island.Item i = read(s); if (!(i.title + i.text).isEmpty()) now.notes.add(i); }
    }

    /** Only counts: the pictures are loaded when the island is opened. */
    private void count() {
        int n = 0;
        try { for (StatusBarNotification s : getActiveNotifications()) if (s.isClearable() && !isCall(s.getNotification()) && (s.getNotification().flags & Notification.FLAG_GROUP_SUMMARY) == 0 && !s.getPackageName().equals(getPackageName())) n++; } catch (Exception e) { }
        now.count = n;
    }

    private final Runnable recount = () -> { count(); if (open) gather(); draw(); };
    private void recount() { main.removeCallbacks(recount); main.postDelayed(recount, 300); }

    @Override public void onNotificationPosted(StatusBarNotification s, RankingMap ranks) {
        Notification n = s.getNotification();
        if (s.getPackageName().equals(getPackageName())) return;
        recount();
        if (isCall(n)) {
            Island.Item i = read(s), old = calls.get(s.getKey());
            if (i.answer == null && i.hang == null && !s.isOngoing()) { calls.remove(s.getKey()); draw(); return; } // a missed call is a message
            if (old != null && !old.rings() && !n.extras.getBoolean(Notification.EXTRA_SHOW_CHRONOMETER)) i.since = old.since;
            if (i.rings() && old == null && SystemClock.elapsedRealtime() < answered - 11000) return; // just answered: this is the last of the ringing
            if (i.rings() && old == null) front = seen = false;
            else if (!i.rings() && old == null) front = true; // you called, or answered in the island: the call screen is there or on its way
            calls.put(s.getKey(), i);
            draw();
            return;
        }
        if (isLive(s)) { lives.put(s.getKey(), read(s)); draw(); return; }
        if (lives.remove(s.getKey()) != null) draw();
        if (s.isOngoing() || (n.flags & Notification.FLAG_GROUP_SUMMARY) != 0 || Notification.CATEGORY_TRANSPORT.equals(n.category) || Notification.CATEGORY_PROGRESS.equals(n.category) || Notification.CATEGORY_SERVICE.equals(n.category)) return;
        if (getSharedPreferences("apps", 0).getBoolean(s.getPackageName(), false)) return; // turned off by the user; calls still come
        Ranking r = new Ranking();
        if (ranks.getRanking(s.getKey(), r) && (r.getImportance() < NotificationManager.IMPORTANCE_DEFAULT || !r.matchesInterruptionFilter())) return; // silent ones, and Do Not Disturb
        Island.Item i = read(s);
        String words = i.title + "\n" + i.text;
        if (words.trim().isEmpty() || words.equals(last.put(s.getKey(), words))) return;
        if (last.size() > 200) last.clear();
        if (locked()) { i.title = i.app; i.text = "New notification"; }
        message = i;
        stay(6000);
        draw();
    }

    @Override public void onNotificationRemoved(StatusBarNotification s) {
        last.remove(s.getKey());
        recount();
        boolean ended = calls.remove(s.getKey()) != null, gone = ended | lives.remove(s.getKey()) != null;
        if (ended) open = false; // it was open for the call
        if (message != null && message.key.equals(s.getKey())) { message = null; gone = true; } // read on the phone
        if (gone) draw();
    }

    // ---- music ----

    private final MediaSessionManager.OnActiveSessionsChangedListener sessions = list -> {
        for (Map.Entry<MediaController, MediaController.Callback> p : players.entrySet()) p.getKey().unregisterCallback(p.getValue());
        players.clear();
        if (list != null) for (MediaController m : list) {
            MediaController.Callback b = new MediaController.Callback() {
                @Override public void onPlaybackStateChanged(PlaybackState s) { choose(); }
                @Override public void onMetadataChanged(MediaMetadata s) { choose(); }
            };
            m.registerCallback(b, main);
            players.put(m, b);
        }
        choose();
    };

    private static boolean plays(MediaController m) { PlaybackState s = m.getPlaybackState(); return s != null && s.getState() == PlaybackState.STATE_PLAYING; }

    private void choose() {
        MediaController best = null;
        for (MediaController m : players.keySet()) if (m.getMetadata() != null && (best == null || (plays(m) && !plays(best)))) best = m;
        if (best == null) { tune = null; draw(); return; }
        final MediaController m = best;
        MediaMetadata d = m.getMetadata();
        Island.Tune t = new Island.Tune();
        t.title = plain(d.getText(MediaMetadata.METADATA_KEY_TITLE));
        t.artist = plain(d.getText(MediaMetadata.METADATA_KEY_ARTIST));
        t.art = d.getBitmap(MediaMetadata.METADATA_KEY_ALBUM_ART);
        if (t.art == null) t.art = d.getBitmap(MediaMetadata.METADATA_KEY_ART);
        if (t.art != null && t.art.getWidth() > 200) try { t.art = android.graphics.Bitmap.createScaledBitmap(t.art, 160, Math.max(1, 160 * t.art.getHeight() / t.art.getWidth()), true); } catch (Exception e) { }
        t.playing = plays(m);
        t.length = d.getLong(MediaMetadata.METADATA_KEY_DURATION);
        t.where = () -> {
            PlaybackState s = m.getPlaybackState();
            return s == null ? 0 : s.getPosition() + (s.getState() == PlaybackState.STATE_PLAYING ? (long) ((SystemClock.elapsedRealtime() - s.getLastPositionUpdateTime()) * s.getPlaybackSpeed()) : 0);
        };
        t.seek = at -> { m.getTransportControls().seekTo(at); stay(7000); };
        t.back = () -> { m.getTransportControls().skipToPrevious(); stay(7000); };
        t.next = () -> { m.getTransportControls().skipToNext(); stay(7000); };
        t.toggle = () -> { if (plays(m)) m.getTransportControls().pause(); else m.getTransportControls().play(); stay(7000); };
        t.open = () -> { PendingIntent p = m.getSessionActivity(); send(p); open = false; draw(); };
        tune = t.title.isEmpty() ? null : t;
        draw();
    }

    // ---- network ----

    /** When the phone's own signs are hidden, the island shows them. */
    private final ContentObserver hidden = new ContentObserver(main) {
        @Override public void onChange(boolean self) {
            String s = null;
            try { s = Settings.Secure.getString(getContentResolver(), "icon_blacklist"); } catch (Exception e) { }
            boolean was = now.full;
            now.full = s != null && Arrays.asList(s.split(",")).contains("clock");
            if (was != now.full && island != null) { detach(); attach(); }
            draw();
        }
    };

    private final ConnectivityManager.NetworkCallback wifi = new ConnectivityManager.NetworkCallback() {
        private final Set<Network> nets = new HashSet<>();
        @Override public void onAvailable(Network n) { nets.add(n); measure(); draw(); }
        @Override public void onLost(Network n) { nets.remove(n); if (nets.isEmpty()) now.wifi = -1; draw(); }
    };

    @SuppressWarnings("deprecation")
    private void measure() { try { now.wifi = WifiManager.calculateSignalLevel(((WifiManager) getApplicationContext().getSystemService(WIFI_SERVICE)).getConnectionInfo().getRssi(), 5); } catch (Exception e) { now.wifi = 4; } }

    private final BroadcastReceiver strength = new BroadcastReceiver() { @Override public void onReceive(Context c, Intent i) { if (now.wifi >= 0) { measure(); draw(); } } };

    @SuppressWarnings("deprecation")
    private final PhoneStateListener mobile = new PhoneStateListener() { @Override public void onSignalStrengthsChanged(SignalStrength s) { now.mobile = s.getLevel(); draw(); } };

    // ---- short events ----

    private int ringer = -1;
    private final BroadcastReceiver sound = new BroadcastReceiver() {
        @Override public void onReceive(Context c, Intent i) {
            int mode = i.getIntExtra(AudioManager.EXTRA_RINGER_MODE, ringer);
            if (ringer >= 0 && mode != ringer) flash(mode == AudioManager.RINGER_MODE_NORMAL ? new Island.Flash(R.drawable.bell, "Ring", "On", 0)
                : new Island.Flash(R.drawable.mute, mode == AudioManager.RINGER_MODE_SILENT ? "Silent" : "Vibrate", "On", Island.RED));
            ringer = mode;
        }
    };

    private Set<Integer> ears;
    private final AudioDeviceCallback devices = new AudioDeviceCallback() {
        private boolean worn(AudioDeviceInfo a) { int t = a.getType(); return a.isSink() && (t == AudioDeviceInfo.TYPE_BLUETOOTH_A2DP || t == 26 || t == AudioDeviceInfo.TYPE_WIRED_HEADPHONES || t == AudioDeviceInfo.TYPE_WIRED_HEADSET || t == 22); }
        @Override public void onAudioDevicesAdded(AudioDeviceInfo[] all) {
            boolean first = ears == null;
            if (first) ears = new HashSet<>();
            for (AudioDeviceInfo a : all) if (worn(a) && ears.add(a.getId()) && !first) {
                boolean wire = a.getType() != AudioDeviceInfo.TYPE_BLUETOOTH_A2DP && a.getType() != 26;
                Island.Flash f = new Island.Flash(R.drawable.ears, wire ? "Headphones" : plain(a.getProductName()), "Connected", 0);
                f.big = true;
                flash(f);
            }
        }
        @Override public void onAudioDevicesRemoved(AudioDeviceInfo[] all) { if (ears != null) for (AudioDeviceInfo a : all) ears.remove(a.getId()); }
    };

    private final Map<String, Boolean> lamps = new HashMap<>();
    private final CameraManager.TorchCallback torch = new CameraManager.TorchCallback() {
        @Override public void onTorchModeChanged(String id, boolean on) {
            Boolean was = lamps.put(id, on);
            if (was != null && was != on) flash(new Island.Flash(R.drawable.torch, "Torch", on ? "On" : "Off", 0));
        }
    };

    private void battery(boolean first, int was, boolean fed) {
        Island.Flash f = null;
        if (first) return;
        if (now.charging && !fed) f = new Island.Flash(0, "Charging", now.battery + "%", Island.GREEN);
        else if (!now.charging && (now.battery <= 20 && was > 20 || now.battery <= 10 && was > 10)) f = new Island.Flash(0, "Low Battery", now.battery + "%", Island.RED);
        if (f == null) return;
        f.level = now.battery;
        flash(f);
    }

    // ---- battery and day ----

    private final BroadcastReceiver power = new BroadcastReceiver() {
        private boolean known;
        @Override public void onReceive(Context c, Intent i) {
            int was = now.battery;
            boolean fed = now.charging, first = !known;
            known = true;
            now.battery = 100 * i.getIntExtra(BatteryManager.EXTRA_LEVEL, 100) / Math.max(1, i.getIntExtra(BatteryManager.EXTRA_SCALE, 100));
            now.charging = i.getIntExtra(BatteryManager.EXTRA_PLUGGED, 0) != 0;
            battery(first, was, fed);
            draw();
        }
    };
    private final BroadcastReceiver time = new BroadcastReceiver() { @Override public void onReceive(Context c, Intent i) { if (Intent.ACTION_SCREEN_OFF.equals(i.getAction())) { open = false; message = null; writing = null; } draw(); } };
}
