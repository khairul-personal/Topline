package app.topline.phone;

import android.accessibilityservice.AccessibilityService;
import android.accessibilityservice.AccessibilityServiceInfo;
import android.content.Intent;
import android.view.accessibility.AccessibilityEvent;

/**
 * Optional. Only lends the island a place above the phone's own top bar and on the lock screen.
 * It may not read the screen (see res/xml/screen.xml). Only during a call it hears which app comes to the front, so that the pill can step aside.
 */
public class Screen extends AccessibilityService {
    static Screen live;

    @Override protected void onServiceConnected() { live = this; Log.add("switch 3 connected"); if (Listener.live != null) Listener.live.again(); }
    @Override public boolean onUnbind(Intent i) { end(); return false; }
    @Override public void onDestroy() { end(); super.onDestroy(); }
    @Override public void onAccessibilityEvent(AccessibilityEvent e) { if (hears && Listener.live != null) Listener.live.window(String.valueOf(e.getPackageName()), String.valueOf(e.getClassName())); }
    @Override public void onInterrupt() { }

    private boolean hears;
    void listen(boolean on) {
        if (hears == on) return;
        try {
            AccessibilityServiceInfo i = getServiceInfo();
            if (i == null) return;
            i.eventTypes = on ? AccessibilityEvent.TYPE_WINDOW_STATE_CHANGED : 0;
            setServiceInfo(i);
            hears = on;
        } catch (Exception e) { }
    }

    private void end() {
        if (live != this) return;
        Log.add("switch 3 disconnected");
        if (Listener.live != null) Listener.live.leave();
        live = null;
        if (Listener.live != null) Listener.live.attach();
    }
}
