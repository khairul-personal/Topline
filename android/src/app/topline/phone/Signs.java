package app.topline.phone;

import android.content.Context;
import android.content.res.Configuration;
import android.graphics.*;
import android.os.Build;
import android.view.*;

/** Time, network, Wi-Fi and battery beside the island. White on a dark theme, black on a light one. One plain drawing, nothing moves. */
class Signs extends View {
    private final Paint p = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final RectF r = new RectF();
    private final Path body = new Path();
    private final float d;
    private Island.Status s = new Island.Status();
    private String seen = "";
    private boolean gone;
    Rect eye; // a camera in a corner: the signs stay beside it

    Signs(Context c) { super(c); d = getResources().getDisplayMetrics().density; }

    /** The phone's plain font, also when a decorative one is chosen in its settings. */
    static Typeface face(int weight) {
        Typeface t = faces.get(weight);
        if (t != null) return t;
        for (String f : new String[]{"/system/fonts/Roboto-Regular.ttf", "/system/fonts/RobotoStatic-Regular.ttf"}) {
            try { if (new java.io.File(f).canRead()) t = new Typeface.Builder(f).setFontVariationSettings("'wght' " + weight).setWeight(weight).build(); } catch (Exception e) { }
            if (t != null) break;
        }
        if (t == null) t = Typeface.create(weight > 450 ? "sans-serif-medium" : "sans-serif", Typeface.NORMAL);
        faces.put(weight, t);
        return t;
    }
    private static final android.util.SparseArray<Typeface> faces = new android.util.SparseArray<>();

    static boolean dark(Context c) { return (c.getResources().getConfiguration().uiMode & Configuration.UI_MODE_NIGHT_MASK) == Configuration.UI_MODE_NIGHT_YES; }

    void set(Island.Status now) {
        s = now;
        String k = s.time + "," + s.mobile + "," + s.wifi + "," + s.battery + "," + s.charging + "," + s.locked + "," + s.before + "," + s.after + "," + dark(getContext());
        if (k.equals(seen)) return; // nothing new: no drawing
        seen = k;
        invalidate();
    }

    /** Videos and games that hide the phone's bar hide these too. */
    @Override public WindowInsets onApplyWindowInsets(WindowInsets i) {
        if (Build.VERSION.SDK_INT >= 30 && Screen.live == null) hide(!i.isVisible(WindowInsets.Type.statusBars())); // above the bar Android does not tell; the feeler does
        return i;
    }

    void hide(boolean g) { if (g != gone) { gone = g; post(this::let); invalidate(); } }

    /** While the phone's bar is there it lies on top and takes the touches. Without it, they must go to the app. Android dims windows that never take touches, so this is only set when needed. */
    private void let() {
        if (Screen.live != null || !(getLayoutParams() instanceof WindowManager.LayoutParams)) return;
        WindowManager.LayoutParams w = (WindowManager.LayoutParams) getLayoutParams();
        if (gone) w.flags |= WindowManager.LayoutParams.FLAG_NOT_TOUCHABLE; else w.flags &= ~WindowManager.LayoutParams.FLAG_NOT_TOUCHABLE;
        try { ((WindowManager) getContext().getSystemService(Context.WINDOW_SERVICE)).updateViewLayout(this, w); } catch (Exception e) { }
    }

    @Override protected void onDraw(Canvas c) {
        if (gone) return;
        boolean dark = dark(getContext());
        int ink = dark ? Color.WHITE : Color.BLACK, pale = dark ? 0x66FFFFFF : 0x55000000, paper = dark ? Color.BLACK : Color.WHITE;
        float y = 21 * d, x = getWidth() - (s.locked ? 55 : 20) * d, clock = 48 * d;
        float from = s.before == 0 ? getWidth() : getWidth() / 2f - s.before * d, to = s.after == 0 ? 0 : getWidth() / 2f + s.after * d; // where the pill is: a sign it would touch stays away
        if (eye != null && eye.centerX() > getWidth() * 2 / 3) x = Math.min(x, eye.left - 6 * d); // the lock screen keeps signs of its own in the corner

        // time
        p.setStyle(Paint.Style.FILL);
        p.setColor(ink);
        p.setShadowLayer(1.5f * d, 0, 0, dark ? 0x66000000 : 0x66FFFFFF); // readable on any app
        p.setTextAlign(Paint.Align.CENTER);
        p.setTypeface(face(600));
        p.setTextSize(16.5f * d);
        float half = p.measureText(s.time) / 2;
        if (eye != null && eye.centerX() < getWidth() / 3) clock = Math.max(clock, eye.right + 4 * d + half);
        if (clock + half <= from) c.drawText(s.time, clock, y + 5.8f * d, p);
        p.clearShadowLayer();

        // battery
        float w = 25 * d, h = 13 * d, nub = 1.6f * d, left = x - nub - 1.2f * d - w;
        if (left < to) return;
        r.set(left, y - h / 2, left + w, y + h / 2);
        body.reset();
        body.addRoundRect(r, 4.2f * d, 4.2f * d, Path.Direction.CW);
        int fill = s.charging ? 0xFF34C759 : s.battery <= 20 ? 0xFFFF3B30 : ink;
        p.setColor(pale);
        c.drawPath(body, p);
        c.drawRoundRect(x - nub, y - 2.1f * d, x, y + 2.1f * d, nub / 2, nub / 2, p);
        c.save();
        c.clipPath(body);
        p.setColor(fill);
        c.drawRect(left, y - h / 2, left + w * s.battery / 100f, y + h / 2, p);
        c.restore();
        p.setColor(s.charging || s.battery <= 20 ? Color.WHITE : paper);
        p.setTypeface(face(700));
        p.setTextSize((s.battery > 99 ? 9.5f : 10.8f) * d);
        c.drawText("" + s.battery, left + w / 2, y + 3.85f * d, p);

        // Wi-Fi
        p.setShadowLayer(1.5f * d, 0, 0, dark ? 0x66000000 : 0x66FFFFFF);
        float end = left - 5.5f * d;
        if (s.wifi >= 0 && end - 16.5f * d >= to) {
            float ww = 16.5f * d, cx = end - ww / 2, by = y + 5.6f * d;
            for (int i = 0; i < 3; i++) {
                float a = (i == 0 ? 0 : 3.9f * i + 0.5f) * d, b = (3.9f * (i + 1) - 0.5f) * d;
                p.setColor(s.wifi > i || i == 0 ? ink : pale);
                body.reset();
                if (i == 0) { body.moveTo(cx, by); r.set(cx - b, by - b, cx + b, by + b); body.arcTo(r, -135, 90); }
                else { r.set(cx - b, by - b, cx + b, by + b); body.arcTo(r, -135, 90, true); r.set(cx - a, by - a, cx + a, by + a); body.arcTo(r, -45, -90); }
                body.close();
                c.drawPath(body, p);
            }
            end -= ww + 5 * d;
        }

        if (s.locked || end - 17.2f * d < to) { p.clearShadowLayer(); return; }

        // mobile network
        float bw = 3.1f * d, step = 4.7f * d, low = y + 5.6f * d;
        for (int i = 0; i < 4; i++) {
            float bx = end - step * (3 - i) - bw, high = (4.2f + 2.4f * i) * d;
            p.setColor(i < s.mobile ? ink : pale);
            c.drawRoundRect(bx, low - high, bx + bw, low, 1 * d, 1 * d, p);
        }
        p.clearShadowLayer();
    }
}
