package app.topline.phone;

import android.app.PendingIntent;
import android.content.Context;
import android.graphics.*;
import android.graphics.drawable.*;
import android.os.SystemClock;
import android.text.TextUtils;
import android.view.*;
import android.widget.*;
import java.text.SimpleDateFormat;
import java.util.*;

/** The island itself, black on a light theme and white on a dark one: its shape, its movement and everything drawn in it. */
class Island extends FrameLayout {
    static final int ORANGE = 0xFFFF9F0A, GREEN = 0xFF30D158, RED = 0xFFFF453A, GREY = 0xFFAEAEB2;

    /** A message or a call. */
    static class Item {
        String key = "", from = "", app = "", title = "", text = "", typed = "";
        Drawable picture;
        PendingIntent open, answer, decline, hang, reply;
        android.app.RemoteInput[] words; // what the app wants to hear in a reply
        boolean video, down; // down: it counts to zero
        long since;
        final List<String> names = new ArrayList<>();
        final List<PendingIntent> others = new ArrayList<>();
        boolean rings() { return answer != null; }
    }

    static class Tune { String title = "", artist = ""; Bitmap art; boolean playing; Runnable back, toggle, next, open; long length; java.util.function.LongSupplier where; java.util.function.LongConsumer seek; }

    /** Something short: charging, silent, headphones, torch. */
    static class Flash {
        int icon, colour, level = -1; // level: shows the battery
        String left = "", right = "";
        boolean big;
        Flash(int icon, String left, String right, int colour) { this.icon = icon; this.left = left; this.right = right; this.colour = colour; }
    }

    /** What the phone's own top bar would show. full: the phone's own signs are hidden, so the island shows them all. */
    static class Status {
        boolean full, charging, locked; int before, after; // how far the closed pill reaches to both sides of the middle, in dp
        int count, battery = 100, mobile, wifi = -1; // 0 to 4, wifi -1 is off
        String time = "";
        List<Item> notes = new ArrayList<>();
    }

    interface Host {
        void clear();
        void pick(Item i);
        void size(int w, int h, int x);
        void swiped();
        void outside();
        void reply(Item i, String words); // null: begin to write
    }

    final float d;
    final int bar, edge, top;
    final boolean whole; // above the phone's own bar: every part of the pill can be touched
    private final Host host;
    private final Paint paper = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final int ink, soft, grey, orange, green; // texts and buttons that can be read on the paper
    private final Path shape = new Path();
    private final GestureDetector hand;
    private float w, h, fastW, fastH, press = 1, toPress = 1, fastPress, age;
    private int toW, toH, tall, broad, wait; // broad and tall: where it listens, also when nothing is drawn
    private long before, began;
    private int frames, late, worst;
    private boolean moving, opens, held, pair;
    private float spot, fastSpot, toSpot; // the circle beside the pill: 0 inside it, 1 on its own
    int cam; // how far the camera is from the middle of the screen
    private View now, old;

    Island(Context c, int bar, Host host) {
        super(c);
        this.bar = bar;
        this.host = host;
        d = getResources().getDisplayMetrics().density;
        edge = dp(9);
        top = dp(4);
        whole = Screen.live != null;
        boolean white = Signs.dark(c) && !c.getSharedPreferences("look", 0).getBoolean("black", false);
        paper.setColor(white ? Color.WHITE : Color.BLACK);
        ink = white ? Color.BLACK : Color.WHITE;
        soft = white ? 0xFFE5E5EA : 0xFF2C2C2E;
        grey = white ? 0xFF6C6C70 : GREY;
        orange = white ? 0xFFC93400 : ORANGE;
        green = white ? 0xFF248A3D : GREEN;
        setWillNotDraw(false);
        hand = new GestureDetector(c, new GestureDetector.SimpleOnGestureListener() {
            @Override public boolean onFling(MotionEvent a, MotionEvent b, float x, float y) {
                if (y < -400 * d / 2 && Math.abs(y) > Math.abs(x)) { Island.this.host.swiped(); return true; }
                if (whole && y > 400 * d / 2 && y > Math.abs(x) && Screen.live != null) { Screen.live.performGlobalAction(android.accessibilityservice.AccessibilityService.GLOBAL_ACTION_NOTIFICATIONS); return true; } // the pull-down panel
                return false;
            }
            @Override public void onLongPress(MotionEvent e) { // as on an iPhone: hold to open
                if (!small() || now == null) return;
                held = true;
                performHapticFeedback(HapticFeedbackConstants.LONG_PRESS);
                now.performClick();
            }
        });
    }

    int dp(float v) { return Math.round(v * d); }

    // ---- shape and movement ----

    void show(View v, int width, int height) { show(v, width, width, height, height); }

    /** tall: how far down the view takes touches, also below the shape. */
    private void show(View v, int broad, int width, int height, int tall) {
        if (old != null) removeView(old);
        old = now;
        now = v;
        addView(v, new LayoutParams(broad, tall, Gravity.TOP | Gravity.CENTER_HORIZONTAL));
        opens = height >= h;
        toW = width;
        toH = height;
        this.tall = tall;
        this.broad = broad;
        toSpot = pair ? 1 : 0;
        pair = false;
        if (w == 0) { w = width; h = height; spot = toSpot; rest(); return; }
        v.setAlpha(0);
        age = 0;
        room((int) Math.max(w, broad) + 2 * edge, Math.max((int) Math.max(h, height) + dp(18), tall), true);
        wait = 2; // the window gets its size first, or the phone would skip the movement
        move();
    }

    /** With the camera in a corner, the way from there to the middle needs the whole width. */
    private void room(int wide, int high, boolean goes) { host.size(cam != 0 && goes ? getResources().getDisplayMetrics().widthPixels : wide, high, cam != 0 && !goes && hidden() ? cam : 0); }

    private void rest() {
        if (old != null) { removeView(old); old = null; }
        if (now != null) { now.setAlpha(1); now.setScaleX(1); now.setScaleY(1); }
        room(broad + 2 * edge, Math.max(toH, tall), false);
        invalidate();
    }

    private void move() { if (moving) return; moving = true; before = 0; frames = late = worst = 0; began = SystemClock.uptimeMillis(); Choreographer.getInstance().postFrameCallback(frame); }
    private final Choreographer.FrameCallback frame = this::step;

    /** A real spring: it keeps its speed when something new happens on the way, and a busy phone makes it slower, never jump. */
    private void step(long time) {
        if (!moving) return;
        if (wait > 0) { wait--; Choreographer.getInstance().postFrameCallback(frame); return; }
        if (before != 0) { int ms = (int) ((time - before) / 1000000); frames++; if (ms > 34) late++; worst = Math.max(worst, ms); }
        float t = before == 0 ? 1 / 60f : Math.min((time - before) / 1e9f, 0.022f);
        before = time;
        age += t;
        float speed = (float) (2 * Math.PI / (opens ? 0.46f : 0.38f)), k = speed * speed, drag = 2 * speed * (opens ? 0.70f : 0.80f);
        float quick = (float) (2 * Math.PI / 0.28f);
        for (int i = 0; i < 5; i++) {
            float s = t / 5;
            fastW += (k * (toW - w) - drag * fastW) * s; w += fastW * s;
            fastH += (k * (toH - h) - drag * fastH) * s; h += fastH * s;
            fastSpot += (k * (toSpot - spot) - drag * fastSpot) * s; spot += fastSpot * s;
            fastPress += (quick * quick * (toPress - press) - 1.2f * quick * fastPress) * s; press += fastPress * s;
        }
        if (old != null) { float a = 1 - age / 0.10f; if (a <= 0) { removeView(old); old = null; } else { old.setAlpha(a); old.setScaleX(0.9f + 0.1f * a); old.setScaleY(0.9f + 0.1f * a); } }
        if (now != null && now.getAlpha() < 1) { float a = Math.max(0, Math.min(1, (age - 0.08f) / 0.20f)); a = a * (2 - a); now.setAlpha(a); now.setScaleX(0.82f + 0.18f * a); now.setScaleY(0.82f + 0.18f * a); }
        invalidate();
        boolean still = Math.abs(w - toW) < 0.6f && Math.abs(h - toH) < 0.6f && Math.abs(fastW) < 12 && Math.abs(fastH) < 12 && Math.abs(spot - toSpot) < 0.01f && Math.abs(fastSpot) < 0.1f && Math.abs(press - toPress) < 0.002f && Math.abs(fastPress) < 0.02f && age > 0.3f;
        if (still) { moving = false; w = toW; h = toH; fastW = fastH = fastPress = fastSpot = 0; spot = toSpot; press = toPress; rest(); if (late > 4 || worst > 120) Log.add("SLOW movement to " + Math.round(toW / d) + "x" + Math.round(toH / d) + ": " + frames + " pictures in " + (SystemClock.uptimeMillis() - began) + " ms, " + late + " late, worst " + worst + " ms"); }
        else Choreographer.getInstance().postFrameCallback(frame);
    }

    @Override protected void onDetachedFromWindow() { moving = false; Choreographer.getInstance().removeFrameCallback(frame); super.onDetachedFromWindow(); }
    private void form() {
        float mid = (top + closedHigh()) / 2f, wide = Math.max(w, 1), low = Math.max(h, mid + 1);
        float high = low < closedHigh() ? 2 * mid - low : top; // smaller than the pill: it gathers around the camera
        float grown = Math.max(0, Math.min(1, (wide - dp(10)) / dp(106)));
        float l = getWidth() / 2f + cam * (1 - grown) - wide / 2, c = Math.min((low - high) / 2, dp(34));
        shape.reset();
        shape.addRoundRect(l, high, l + wide, low, c, c, Path.Direction.CW);
        if (spot > 0.02f) shape.addCircle(l + wide + dp(38) * spot - dp(17), mid, dp(17) * Math.min(spot, 1.1f), Path.Direction.CW);
    }

    private boolean small() { return toH <= closedHigh(); }
    private boolean hidden() { return toH < closedHigh(); }

    @Override protected void dispatchDraw(Canvas c) {
        if (hidden() && !moving) return; // behind the camera: nothing to draw
        form();
        c.save();
        if (press != 1) c.scale(press, press, getWidth() / 2f, small() ? (top + h) / 2 : top);
        c.drawPath(shape, paper);
        c.clipPath(shape);
        super.dispatchDraw(c);
        c.restore();
    }

    @Override public boolean dispatchTouchEvent(MotionEvent e) {
        int what = e.getActionMasked();
        if (what == MotionEvent.ACTION_OUTSIDE) { host.outside(); return true; }
        boolean ends = what == MotionEvent.ACTION_UP || what == MotionEvent.ACTION_CANCEL;
        if (what == MotionEvent.ACTION_DOWN) { held = false; if (!hidden()) { toPress = small() ? 1.07f : 0.985f; move(); } }
        if (ends && toPress != 1) { toPress = 1; move(); }
        if ((hand.onTouchEvent(e) || held) && what == MotionEvent.ACTION_UP) e.setAction(MotionEvent.ACTION_CANCEL);
        super.dispatchTouchEvent(e);
        return true;
    }
    // ---- what it can show ----

    int wide() { return Math.min(getResources().getDisplayMetrics().widthPixels - dp(28), dp(400)); }
    int closedHigh() { return top + dp(34); }
    int reach() { return whole ? closedHigh() + dp(2) : bar + dp(12); } // the phone's own bar takes every touch above its edge, so the pill listens a little below itself

    /** Closed: hidden behind the camera, or a pill around it when there is music, a call or a timer. */
    void closed(Status s, Tune tune, Item call, Item live, OnClickListener tap, OnClickListener second) {
        boolean plays = tune != null && tune.playing;
        if ((call != null ? 1 : 0) + (live != null ? 1 : 0) + (plays ? 1 : 0) > 1) { two(tune, call, live, tap, second); return; }
        LinearLayout row = line();
        row.setPadding(dp(9), top, dp(11), reach() - closedHigh());
        int width = dp(116);
        if (call != null) {
            row.addView(sign(R.drawable.call, green, 15));
            gap(row);
            row.addView(clock(call, 13, green));
            width = dp(168);
        } else if (live != null) {
            row.addView(picture(live.picture, 22, 11));
            gap(row);
            row.addView(clock(live, 13, orange));
            width = dp(172);
        } else if (tune != null && tune.playing) {
            row.addView(picture(tune.art == null ? null : new BitmapDrawable(getResources(), tune.art), 22, 6));
            gap(row);
            row.addView(new Bars(getContext()), new LinearLayout.LayoutParams(dp(16), dp(14)));
            width = dp(168);
        } else {
            row.setOnClickListener(tap);
            show(row, width, dp(10), (top + closedHigh()) / 2 + dp(5), reach()); // a point in the camera
            return;
        }
        row.setOnClickListener(tap);
        show(row, width, width, closedHigh(), reach());
    }

    /** Two things at once: the more important one in the pill, the other in a circle beside it. */
    private void two(Tune tune, Item call, Item live, OnClickListener tap, OnClickListener second) {
        Drawable art = tune == null || tune.art == null ? null : new BitmapDrawable(getResources(), tune.art);
        LinearLayout row = line(), pill = line();
        row.setPadding(dp(49), top, 0, reach() - closedHigh());
        pill.addView(call != null ? sign(R.drawable.call, green, 15) : picture(live.picture, 22, 11));
        gap(pill);
        pill.addView(call != null ? clock(call, 13, green) : clock(live, 13, orange));
        row.addView(pill, new LinearLayout.LayoutParams(dp(116), -1));
        FrameLayout circle = new FrameLayout(getContext());
        circle.addView(call != null && live != null ? picture(live.picture, 24, 12) : picture(art, 24, 12), new FrameLayout.LayoutParams(dp(24), dp(24), Gravity.CENTER));
        circle.setOnClickListener(second);
        LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(dp(34), dp(34));
        p.leftMargin = dp(15);
        row.addView(circle, p);
        row.setOnClickListener(tap);
        pair = true;
        show(row, dp(216), dp(136), closedHigh(), reach());
    }

    /** The waiting notifications, newest first. Returns how high they are. */
    private int notes(LinearLayout all, List<Item> notes) {
        if (notes.isEmpty()) return 0;
        int most = Math.min(4, notes.size());
        for (int i = 0; i < most; i++) {
            final Item n = notes.get(i);
            LinearLayout r = line();
            r.addView(picture(n.picture, 30, 15));
            r.addView(two(n.title.isEmpty() ? n.app : n.title, n.text), grow(11, 4));
            r.setOnClickListener(v -> host.pick(n));
            all.addView(r, new LinearLayout.LayoutParams(-1, dp(46)));
        }
        LinearLayout end = line();
        end.addView(text(notes.size() > most ? (notes.size() - most) + " more" : "", 13, grey, false), new LinearLayout.LayoutParams(0, -2, 1));
        TextView c = text("Clear all", 14, orange, true);
        c.setPadding(dp(14), dp(9), dp(4), dp(9));
        c.setOnClickListener(v -> host.clear());
        end.addView(c);
        all.addView(end, new LinearLayout.LayoutParams(-1, dp(38)));
        return 46 * most + 38;
    }

    /** A short event, beside the camera or, when big, below it. */
    void flash(Flash f) {
        if (f.big) {
            LinearLayout row = row();
            row.addView(round(f.icon, soft, 38, () -> { }));
            row.addView(two(f.left, f.right), grow(12, 4));
            show(row, wide(), bar + dp(54));
            return;
        }
        int colour = f.colour == GREEN ? green : f.colour == 0 ? ink : f.colour;
        LinearLayout row = line(), left = line(), right = line();
        row.setPadding(dp(16), top, dp(16), reach() - closedHigh());
        right.setGravity(Gravity.CENTER_VERTICAL | Gravity.END);
        if (f.icon != 0) left.addView(sign(f.icon, colour, 17));
        TextView t = text(f.left, 14.5f, ink, true);
        t.setPadding(f.icon == 0 ? 0 : dp(7), 0, 0, 0);
        left.addView(t);
        right.addView(text(f.right, 14.5f, colour, true));
        if (f.level >= 0) { LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(dp(18), dp(18)); p.leftMargin = dp(7); right.addView(new Ring(getContext(), f.level, f.colour == GREEN, false), p); }
        row.addView(left, new LinearLayout.LayoutParams(0, -2, 1));
        row.addView(new View(getContext()), new LinearLayout.LayoutParams(dp(54), 1)); // the camera
        row.addView(right, new LinearLayout.LayoutParams(0, -2, 1));
        show(row, wide(), wide(), closedHigh(), reach());
    }

    void message(Item m, OnClickListener tap) {
        LinearLayout row = row();
        row.addView(picture(m.picture, 34, 17));
        row.addView(two(m.title.isEmpty() ? m.app : m.title, m.text), grow(11, 4));
        if (m.reply != null) { View r = pill("Reply", soft, () -> host.reply(m, null)); r.setLayoutParams(new LinearLayout.LayoutParams(dp(68), dp(34))); row.addView(r); }
        row.setOnClickListener(tap);
        show(row, wide(), bar + dp(52));
    }

    /** Writing an answer. */
    void writing(Item m) {
        LinearLayout all = column(), top = line(), low = line();
        top.addView(picture(m.picture, 34, 17));
        top.addView(two(m.title.isEmpty() ? m.app : m.title, m.text), grow(11, 4));
        all.addView(top, new LinearLayout.LayoutParams(-1, dp(44)));
        final EditText e = new EditText(getContext());
        e.setTextColor(ink);
        e.setHintTextColor(grey);
        e.setHint("Reply");
        e.setTextSize(android.util.TypedValue.COMPLEX_UNIT_DIP, 15);
        e.setTypeface(Signs.face(400));
        e.setSingleLine();
        e.setPadding(dp(14), 0, dp(14), 0);
        e.setInputType(android.text.InputType.TYPE_CLASS_TEXT | android.text.InputType.TYPE_TEXT_FLAG_CAP_SENTENCES | android.text.InputType.TYPE_TEXT_FLAG_AUTO_CORRECT);
        e.setImeOptions(android.view.inputmethod.EditorInfo.IME_ACTION_SEND | android.view.inputmethod.EditorInfo.IME_FLAG_NO_EXTRACT_UI);
        GradientDrawable g = new GradientDrawable();
        g.setCornerRadius(dp(19));
        g.setColor(soft);
        e.setBackground(g);
        e.setText(m.typed);
        e.setSelection(m.typed.length());
        e.addTextChangedListener(new android.text.TextWatcher() {
            @Override public void beforeTextChanged(CharSequence s, int a, int b, int c) { }
            @Override public void onTextChanged(CharSequence s, int a, int b, int c) { m.typed = s.toString(); }
            @Override public void afterTextChanged(android.text.Editable s) { }
        });
        final Runnable send = () -> { String s = e.getText().toString().trim(); if (!s.isEmpty()) host.reply(m, s); };
        e.setOnEditorActionListener((v, id, k) -> { send.run(); return true; });
        low.addView(e, new LinearLayout.LayoutParams(0, dp(38), 1));
        View b = pill("Send", GREEN, send);
        ((TextView) b).setTextColor(Color.WHITE);
        LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(dp(68), dp(38));
        p.leftMargin = dp(8);
        b.setLayoutParams(p);
        low.addView(b);
        all.addView(low, new LinearLayout.LayoutParams(-1, dp(50)));
        show(all, wide(), bar + dp(106));
        e.requestFocus();
        e.postDelayed(() -> { if (e.isAttachedToWindow()) ((android.view.inputmethod.InputMethodManager) getContext().getSystemService(Context.INPUT_METHOD_SERVICE)).showSoftInput(e, 0); }, 350);
    }
    @Override public boolean dispatchKeyEvent(KeyEvent e) {
        if (e.getKeyCode() == KeyEvent.KEYCODE_BACK) { if (e.getAction() == KeyEvent.ACTION_UP) host.swiped(); return true; }
        return super.dispatchKeyEvent(e);
    }

    void ringing(Item c, Runnable answer, Runnable decline) {
        LinearLayout row = row();
        row.addView(picture(c.picture, 42, 21));
        row.addView(two(c.title.isEmpty() ? c.app : c.title, (c.app.isEmpty() ? "Incoming" : c.app) + (c.video ? " video call" : " call")), grow(11, 8));
        row.addView(round(R.drawable.end, RED, 42, decline));
        View green = round(R.drawable.call, GREEN, 42, answer);
        ((LinearLayout.LayoutParams) green.getLayoutParams()).leftMargin = dp(12);
        row.addView(green);
        show(row, wide(), bar + dp(62));
    }

    /** A call that is going on, opened. Only the buttons that the app itself offers. */
    void talking(Item c, java.util.function.Consumer<PendingIntent> press, OnClickListener tap) {
        LinearLayout all = column();
        LinearLayout top = line();
        top.addView(picture(c.picture, 40, 20));
        top.addView(two(c.title.isEmpty() ? c.app : c.title, c.app), grow(11, 8));
        top.addView(clock(c, 15, c.down ? orange : green));
        top.setOnClickListener(tap);
        all.addView(top, new LinearLayout.LayoutParams(-1, dp(48)));
        LinearLayout keys = line();
        keys.setGravity(Gravity.CENTER);
        for (int i = 0; i < Math.min(2, c.others.size()); i++) { final PendingIntent p = c.others.get(i); keys.addView(pill(c.names.get(i), soft, () -> press.accept(p))); }
        if (c.hang != null) keys.addView(pill("End call", RED, () -> press.accept(c.hang)));
        boolean any = keys.getChildCount() > 0;
        if (any) all.addView(keys, new LinearLayout.LayoutParams(-1, dp(52)));
        show(all, wide(), bar + dp(any ? 112 : 60));
    }

    void music(Tune t, Status s) {
        LinearLayout all = column();
        LinearLayout top = line();
        top.addView(picture(t.art == null ? null : new BitmapDrawable(getResources(), t.art), 46, 10));
        top.addView(two(t.title, t.artist), grow(12, 4));
        top.setOnClickListener(v -> t.open.run());
        all.addView(top, new LinearLayout.LayoutParams(-1, dp(52)));
        boolean known = t.length > 0 && t.where != null;
        if (known) all.addView(new Line(getContext(), t, ink, grey), new LinearLayout.LayoutParams(-1, dp(26)));
        LinearLayout keys = line();
        keys.setGravity(Gravity.CENTER);
        int[] signs = {R.drawable.back, t.playing ? R.drawable.pause : R.drawable.play, R.drawable.next};
        Runnable[] does = {t.back, t.toggle, t.next};
        for (int i = 0; i < 3; i++) { View b = round(signs[i], i == 1 ? soft : 0, 44, does[i]); ((LinearLayout.LayoutParams) b.getLayoutParams()).setMargins(dp(12), 0, dp(12), 0); keys.addView(b); }
        all.addView(keys, new LinearLayout.LayoutParams(-1, dp(54)));
        int more = notes(all, s.notes);
        show(all, wide(), bar + dp((known ? 144 : 118) + more));
    }

    void widgets(Status s) {
        LinearLayout all = column(), row = line();
        Date t = new Date();
        LinearLayout left = new LinearLayout(getContext());
        left.setOrientation(LinearLayout.VERTICAL);
        left.addView(text(new SimpleDateFormat("EEEE", Locale.ENGLISH).format(t), 15, orange, true));
        left.addView(text(new SimpleDateFormat("d MMMM yyyy", Locale.ENGLISH).format(t), 13, grey, false));
        row.addView(left, grow(4, 8));
        row.addView(text(s.battery + "%", 15, ink, true));
        LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(dp(40), dp(40));
        p.leftMargin = dp(10);
        row.addView(new Ring(getContext(), s.battery, s.charging, true), p);
        all.addView(row, new LinearLayout.LayoutParams(-1, dp(52)));
        int more = notes(all, s.notes);
        show(all, wide(), bar + dp(64 + more));
    }

    // ---- building blocks ----

    private LinearLayout line() { LinearLayout r = new LinearLayout(getContext()); r.setGravity(Gravity.CENTER_VERTICAL); return r; }
    private LinearLayout row() { LinearLayout r = line(); r.setPadding(dp(16), bar - dp(2), dp(16), dp(8)); return r; }
    private LinearLayout column() { LinearLayout r = new LinearLayout(getContext()); r.setOrientation(LinearLayout.VERTICAL); r.setPadding(dp(16), bar, dp(16), dp(8)); return r; }
    private LinearLayout.LayoutParams grow(float left, float right) { LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(0, -2, 1); p.leftMargin = dp(left); p.rightMargin = dp(right); return p; }
    private void gap(LinearLayout r) { r.addView(new View(getContext()), new LinearLayout.LayoutParams(0, 1, 1)); }

    private TextView text(String s, float size, int colour, boolean bold) {
        TextView t = new TextView(getContext());
        t.setText(s);
        t.setTextColor(colour);
        t.setTextSize(android.util.TypedValue.COMPLEX_UNIT_DIP, size);
        t.setTypeface(Signs.face(bold ? 600 : 400));
        t.setSingleLine();
        t.setEllipsize(TextUtils.TruncateAt.END);
        t.setIncludeFontPadding(false);
        return t;
    }

    private View two(String a, String b) {
        LinearLayout c = new LinearLayout(getContext());
        c.setOrientation(LinearLayout.VERTICAL);
        c.addView(text(a, 15, ink, true));
        if (b != null && !b.isEmpty()) { TextView t = text(b, 13.5f, grey, false); t.setPadding(0, dp(3), 0, 0); c.addView(t); }
        return c;
    }

    private View clock(Item i, float size, int colour) {
        if (i.since <= 0) return text("Call", size, colour, true); // not answered yet: no time
        Chronometer c = new Chronometer(getContext());
        c.setTextColor(colour);
        c.setTextSize(android.util.TypedValue.COMPLEX_UNIT_DIP, size);
        c.setTypeface(Signs.face(600));
        c.setCountDown(i.down);
        c.setBase(SystemClock.elapsedRealtime() - System.currentTimeMillis() + (i.down ? i.since : Math.min(i.since, System.currentTimeMillis())));
        c.start();
        return c;
    }

    private ImageView sign(int id, int colour, float size) {
        ImageView i = new ImageView(getContext());
        i.setImageResource(id);
        i.setColorFilter(colour);
        i.setLayoutParams(new LinearLayout.LayoutParams(dp(size), dp(size)));
        return i;
    }

    private View round(int id, int colour, float size, final Runnable does) {
        ImageView i = sign(id, colour == RED || colour == GREEN ? Color.WHITE : ink, size);
        GradientDrawable g = new GradientDrawable();
        g.setShape(GradientDrawable.OVAL);
        g.setColor(colour);
        i.setBackground(new RippleDrawable(android.content.res.ColorStateList.valueOf(0x55888888), g, null));
        int p = dp(size * 0.25f);
        i.setPadding(p, p, p, p);
        i.setOnClickListener(v -> does.run());
        return i;
    }

    private View pill(String s, int colour, final Runnable does) {
        TextView t = text(s, 14, colour == RED ? Color.WHITE : ink, true);
        t.setGravity(Gravity.CENTER);
        GradientDrawable g = new GradientDrawable();
        g.setCornerRadius(dp(19));
        g.setColor(colour);
        t.setBackground(new RippleDrawable(android.content.res.ColorStateList.valueOf(0x55888888), g, null));
        LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(0, dp(38), 1);
        p.setMargins(dp(4), 0, dp(4), 0);
        t.setLayoutParams(p);
        t.setOnClickListener(v -> does.run());
        return t;
    }

    private View picture(Drawable p, float size, final float corner) {
        ImageView i = new ImageView(getContext());
        i.setScaleType(ImageView.ScaleType.CENTER_CROP);
        if (p != null) i.setImageDrawable(p); else i.setBackgroundColor(soft);
        i.setOutlineProvider(new ViewOutlineProvider() { @Override public void getOutline(View v, Outline o) { o.setRoundRect(0, 0, v.getWidth(), v.getHeight(), dp(corner)); } });
        i.setClipToOutline(true);
        i.setLayoutParams(new LinearLayout.LayoutParams(dp(size), dp(size)));
        return i;
    }

    /** The battery. */
    private static class Ring extends View {
        private final Paint p = new Paint(Paint.ANTI_ALIAS_FLAG);
        private final int level; private final boolean charging, big;
        Ring(Context c, int level, boolean charging, boolean big) { super(c); this.level = level; this.charging = charging; this.big = big; }
        @Override protected void onDraw(Canvas c) {
            float t = getWidth() * (big ? 0.11f : 0.17f), o = t / 2;
            p.setStyle(Paint.Style.STROKE); p.setStrokeWidth(t); p.setStrokeCap(Paint.Cap.ROUND);
            p.setColor(0x55888888); c.drawArc(o, o, getWidth() - o, getHeight() - o, 0, 360, false, p);
            p.setColor(charging || level > 20 ? GREEN : RED); c.drawArc(o, o, getWidth() - o, getHeight() - o, -90, 3.6f * level, false, p);
            if (charging) { p.setStyle(Paint.Style.FILL); c.drawCircle(getWidth() / 2f, getHeight() / 2f, getWidth() * 0.14f, p); }
        }
    }

    /** Music is playing: small dancing bars, 12 pictures a second and none while the screen is off. */
    private static class Bars extends View {
        private final Paint p = new Paint(Paint.ANTI_ALIAS_FLAG);
        Bars(Context c) { super(c); p.setColor(ORANGE); }
        @Override protected void onDraw(Canvas c) {
            float w = getWidth() / 9f, h = getHeight();
            double t = SystemClock.uptimeMillis() / 1000.0;
            for (int i = 0; i < 5; i++) {
                float high = (float) (0.55 + 0.27 * Math.sin(t * (6.1 + 1.7 * i) + i * 1.9) + 0.18 * Math.sin(t * (9.7 - 1.1 * i) + i));
                high = Math.max(0.22f, Math.min(1, high));
                c.drawRoundRect(i * 2 * w, h / 2 * (1 - high), i * 2 * w + w, h / 2 * (1 + high), w / 2, w / 2, p);
            }
            Display s = getDisplay();
            postInvalidateDelayed(s != null && s.getState() == Display.STATE_ON ? 83 : 2000);
        }
    }

    /** Where the song is. Drag to go to another place. Drawn once a second. */
    private static class Line extends View {
        private final Paint p = new Paint(Paint.ANTI_ALIAS_FLAG);
        private final Tune t; private final int ink, grey; private final float d;
        private float drag = -1;
        Line(Context c, Tune t, int ink, int grey) { super(c); this.t = t; this.ink = ink; this.grey = grey; d = getResources().getDisplayMetrics().density; }
        private static String say(long ms) { long s = Math.max(0, ms) / 1000; return s >= 3600 ? String.format(Locale.ENGLISH, "%d:%02d:%02d", s / 3600, s / 60 % 60, s % 60) : String.format(Locale.ENGLISH, "%d:%02d", s / 60, s % 60); }
        @Override protected void onDraw(Canvas c) {
            float side = 44 * d, w = getWidth() - 2 * side, y = getHeight() / 2f, high = (drag >= 0 ? 4 : 2.5f) * d;
            float part = drag >= 0 ? drag : Math.max(0, Math.min(1, t.where.getAsLong() / (float) t.length));
            p.setColor(0x55888888); c.drawRoundRect(side, y - high, side + w, y + high, high, high, p);
            p.setColor(ink); c.drawRoundRect(side, y - high, side + Math.max(2 * high, w * part), y + high, high, high, p);
            p.setColor(grey); p.setTextSize(11.5f * d); p.setTypeface(Signs.face(500));
            p.setTextAlign(Paint.Align.LEFT); c.drawText(say((long) (part * t.length)), 0, y + 4 * d, p);
            p.setTextAlign(Paint.Align.RIGHT); c.drawText("-" + say((long) ((1 - part) * t.length)), getWidth(), y + 4 * d, p);
            if (t.playing) postInvalidateDelayed(1000);
        }
        @Override public boolean onTouchEvent(MotionEvent e) {
            drag = Math.max(0, Math.min(1, (e.getX() - 44 * d) / (getWidth() - 88 * d)));
            if (e.getActionMasked() == MotionEvent.ACTION_UP) { t.seek.accept((long) (drag * t.length)); drag = -1; }
            if (e.getActionMasked() == MotionEvent.ACTION_CANCEL) drag = -1;
            invalidate();
            return true;
        }
    }
}