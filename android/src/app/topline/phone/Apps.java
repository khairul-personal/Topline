package app.topline.phone;

import android.app.Activity;
import android.content.*;
import android.content.pm.*;
import android.graphics.Color;
import android.graphics.drawable.Drawable;
import android.os.Bundle;
import android.view.*;
import android.widget.*;
import java.util.*;

/** Which apps may open the pill with a message. Only the ones that are turned off are kept. */
public class Apps extends Activity {
    private static class One { String name, from; Drawable icon; }

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        final float d = getResources().getDisplayMetrics().density;
        final int side = Math.round(20 * d);
        getWindow().setStatusBarColor(0xFF1C1C1E);
        getWindow().setNavigationBarColor(0xFF1C1C1E);
        final SharedPreferences off = getSharedPreferences("apps", 0);
        final ListView list = new ListView(this);
        list.setBackgroundColor(0xFF1C1C1E);
        list.setFitsSystemWindows(true);
        list.setDivider(null);
        TextView head = new TextView(this);
        head.setText("Apps that open the pill\nMessages of the others stay in the pull-down panel. Calls always show.");
        head.setTextColor(Color.WHITE);
        head.setTextSize(16);
        head.setTypeface(Signs.face(500));
        head.setPadding(side, side + side / 2, side, side / 2);
        list.addHeaderView(head, null, false);
        setContentView(list);
        new Thread(() -> {
            final PackageManager pm = getPackageManager();
            final Map<String, One> all = new HashMap<>();
            for (ResolveInfo r : pm.queryIntentActivities(new Intent(Intent.ACTION_MAIN).addCategory(Intent.CATEGORY_LAUNCHER), 0)) {
                One o = new One();
                o.from = r.activityInfo.packageName;
                o.name = r.activityInfo.applicationInfo.loadLabel(pm).toString();
                if (!o.from.equals(getPackageName())) all.put(o.from, o);
            }
            final List<One> sorted = new ArrayList<>(all.values());
            Collections.sort(sorted, (x, y) -> x.name.compareToIgnoreCase(y.name));
            runOnUiThread(() -> list.setAdapter(new ArrayAdapter<One>(this, 0, sorted) {
                @Override public View getView(int n, View old, ViewGroup g) {
                    final One o = getItem(n);
                    Switch s = old instanceof Switch ? (Switch) old : new Switch(Apps.this);
                    s.setOnCheckedChangeListener(null);
                    if (o.icon == null) try { o.icon = pm.getApplicationIcon(o.from); } catch (Exception e) { o.icon = pm.getDefaultActivityIcon(); }
                    o.icon.setBounds(0, 0, Math.round(32 * d), Math.round(32 * d));
                    s.setCompoundDrawables(o.icon, null, null, null);
                    s.setCompoundDrawablePadding(Math.round(14 * d));
                    s.setText(o.name);
                    s.setTextColor(Color.WHITE);
                    s.setTextSize(16);
                    s.setPadding(side, Math.round(10 * d), side, Math.round(10 * d));
                    s.setChecked(!off.getBoolean(o.from, false));
                    s.setOnCheckedChangeListener((v, yes) -> { if (yes) off.edit().remove(o.from).apply(); else off.edit().putBoolean(o.from, true).apply(); });
                    return s;
                }
            }));
        }).start();
    }
}