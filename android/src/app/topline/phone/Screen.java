package app.topline.phone;

import android.accessibilityservice.AccessibilityService;
import android.content.Intent;
import android.view.accessibility.AccessibilityEvent;

/**
 * Optional. Only lends the island a place above the phone's own top bar and on the lock screen.
 * It asks for no events and may not read the screen (see res/xml/screen.xml).
 */
public class Screen extends AccessibilityService {
    static Screen live;

    @Override protected void onServiceConnected() { live = this; if (Listener.live != null) Listener.live.again(); }
    @Override public boolean onUnbind(Intent i) { end(); return false; }
    @Override public void onDestroy() { end(); super.onDestroy(); }
    @Override public void onAccessibilityEvent(AccessibilityEvent e) { }
    @Override public void onInterrupt() { }

    private void end() {
        if (live != this) return;
        if (Listener.live != null) Listener.live.leave();
        live = null;
        if (Listener.live != null) Listener.live.attach();
    }
}
