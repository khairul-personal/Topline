package app.topline.tester;

import android.app.Activity;
import android.content.Intent;
import android.graphics.drawable.GradientDrawable;
import android.os.Bundle;
import android.view.*;

/** An empty, colourful screen. "--ez full true" hides the phone's bar, like a video. */
public class Wall extends Activity {
    @Override protected void onCreate(Bundle b) { super.onCreate(b); look(getIntent()); }
    @Override protected void onNewIntent(Intent i) { super.onNewIntent(i); look(i); }
    int[] colours() { return new int[]{0xFF1B1464, 0xFF6C3BAA, 0xFFE8638B}; }
    private void look(Intent i) {
        View v = new View(this);
        int plain = i.getIntExtra("plain", 0); // one colour, for recordings
        if (plain != 0) v.setBackgroundColor(plain); else v.setBackground(new GradientDrawable(GradientDrawable.Orientation.TL_BR, colours()));
        setContentView(v);
        getWindow().setStatusBarColor(0);
        getWindow().setNavigationBarColor(0);
        getWindow().setDecorFitsSystemWindows(false);
        getWindow().getAttributes().layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES;
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        WindowInsetsController c = v.getWindowInsetsController();
        v.post(() -> { WindowInsetsController k = v.getWindowInsetsController(); if (k == null) return; if (i.getBooleanExtra("full", false)) k.hide(WindowInsets.Type.statusBars()); else k.show(WindowInsets.Type.statusBars()); });
    }
}