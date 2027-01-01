package app.topline.tester;

import android.app.*;
import android.content.*;
import android.graphics.*;
import android.graphics.drawable.Icon;
import android.hardware.camera2.CameraManager;
import android.media.*;
import android.media.session.*;
import android.os.*;
import android.util.Log;

/** am start-foreground-service -n app.topline.tester/.Fake -a ring | dial | talk | end | music | quiet | message | timer | notimer | light | dark | vibrate | loud | stop */
public class Fake extends Service {
    private static final String WHO = "Alex Morgan";
    private NotificationManager notes;
    private MediaSession player;
    private boolean plays;
    private long at;

    @Override public IBinder onBind(Intent i) { return null; }

    @Override public void onCreate() {
        notes = getSystemService(NotificationManager.class);
        for (String c : new String[]{"calls", "chat"}) { NotificationChannel n = new NotificationChannel(c, c, NotificationManager.IMPORTANCE_DEFAULT); n.setSound(null, null); notes.createNotificationChannel(n); }
        notes.createNotificationChannel(new NotificationChannel("quiet", "quiet", NotificationManager.IMPORTANCE_MIN));
        startForeground(1, new Notification.Builder(this, "quiet").setSmallIcon(android.R.drawable.ic_media_play).setContentTitle("Topline tester").build());
    }

    private static void say(String s) { Log.i("ToplineTester", s); }
    private PendingIntent to(String what) { return PendingIntent.getService(this, what.hashCode(), new Intent(this, Fake.class).setAction(what), PendingIntent.FLAG_UPDATE_CURRENT | (what.equals("replied") ? PendingIntent.FLAG_MUTABLE : PendingIntent.FLAG_IMMUTABLE)); }
    private PendingIntent screen() { return PendingIntent.getActivity(this, 5, new Intent(this, FakeCallActivity.class).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK), PendingIntent.FLAG_IMMUTABLE); }

    private static Bitmap art(String letter, int a, int b) {
        Bitmap m = Bitmap.createBitmap(160, 160, Bitmap.Config.ARGB_8888);
        Canvas c = new Canvas(m);
        Paint p = new Paint(Paint.ANTI_ALIAS_FLAG);
        p.setShader(new LinearGradient(0, 0, 160, 160, a, b, Shader.TileMode.CLAMP));
        c.drawRect(0, 0, 160, 160, p);
        p.setShader(null); p.setColor(Color.WHITE); p.setTextSize(78); p.setTextAlign(Paint.Align.CENTER); p.setTypeface(Typeface.create("sans-serif-medium", 0));
        c.drawText(letter, 80, 108, p);
        return m;
    }

    private void call(Notification.CallStyle style, long since) {
        Notification.Builder n = new Notification.Builder(this, "calls").setSmallIcon(android.R.drawable.sym_action_call).setContentTitle(WHO).setContentText("Voice call").setStyle(style)
            .setLargeIcon(art("A", 0xFF5E5CE6, 0xFFBF5AF2)).setCategory(Notification.CATEGORY_CALL).setContentIntent(screen()).setFullScreenIntent(screen(), false).setOngoing(true);
        if (since > 0) n.setUsesChronometer(true).setShowWhen(true).setWhen(since);
        notes.notify(2, n.build());
    }
    private Person who() { return new Person.Builder().setName(WHO).setIcon(Icon.createWithBitmap(art("A", 0xFF5E5CE6, 0xFFBF5AF2))).build(); }

    @Override public int onStartCommand(Intent i, int f, int id) {
        String a = i == null || i.getAction() == null ? "" : i.getAction();
        say("got " + a);
        switch (a) {
            case "ring": call(Notification.CallStyle.forIncomingCall(who(), to("decline"), to("answer")), 0); break;
            case "answer": // as WhatsApp does: the ringing comes once more, then the call
                call(Notification.CallStyle.forIncomingCall(who(), to("decline"), to("answer")), 0);
                if (!i.getBooleanExtra("still", false)) try { screen().send(); } catch (Exception e) { }
                new Handler(Looper.getMainLooper()).postDelayed(() -> call(Notification.CallStyle.forOngoingCall(who(), to("end")), System.currentTimeMillis()), 500);
                break;
            case "dial": call(Notification.CallStyle.forOngoingCall(who(), to("end")), 0); break;
            case "talk": call(Notification.CallStyle.forOngoingCall(who(), to("end")), System.currentTimeMillis() - 1000L * i.getIntExtra("ago", 0)); break;
            case "decline": case "end": notes.cancel(2); break;
            case "message":
                String t = i.getStringExtra("text");
                notes.notify(3, new Notification.Builder(this, "chat").setSmallIcon(android.R.drawable.sym_action_chat).setContentTitle(WHO).setContentText(t == null ? "Are we still on for lunch?" : t).setLargeIcon(art("A", 0xFF5E5CE6, 0xFFBF5AF2)).setContentIntent(to("opened")).setAutoCancel(true)
                    .addAction(new Notification.Action.Builder(null, "Reply", to("replied")).addRemoteInput(new RemoteInput.Builder("words").setLabel("Reply").build()).build()).build());
                break;
            case "replied": Bundle b = RemoteInput.getResultsFromIntent(i); say("reply text: " + (b == null ? "none" : b.getCharSequence("words"))); notes.cancel(3); break;
            case "timer": notes.notify(4, new Notification.Builder(this, "quiet").setSmallIcon(android.R.drawable.ic_menu_recent_history).setContentTitle("Timer").setCategory("stopwatch").setOngoing(true).setUsesChronometer(true).setChronometerCountDown(true).setShowWhen(true).setWhen(System.currentTimeMillis() + 299000).setLargeIcon(art("T", 0xFFFF9F0A, 0xFFFF6B00)).build()); break;
            case "notimer": notes.cancel(4); break;
            case "music": plays = true; at = 64000; music(); break;
            case "quiet": if (player != null) { player.release(); player = null; } break;
            case "light": case "dark": try { CameraManager c = getSystemService(CameraManager.class); c.setTorchMode(c.getCameraIdList()[0], a.equals("light")); } catch (Exception e) { say("torch " + e); } break;
            case "vibrate": getSystemService(AudioManager.class).setRingerMode(AudioManager.RINGER_MODE_VIBRATE); break;
            case "loud": getSystemService(AudioManager.class).setRingerMode(AudioManager.RINGER_MODE_NORMAL); break;
            case "stop": notes.cancelAll(); if (player != null) player.release(); player = null; stopForeground(true); stopSelf(); break;
        }
        return START_NOT_STICKY;
    }

    private void music() {
        if (player == null) {
            player = new MediaSession(this, "tester");
            player.setMetadata(new MediaMetadata.Builder().putString(MediaMetadata.METADATA_KEY_TITLE, "Golden Hour").putString(MediaMetadata.METADATA_KEY_ARTIST, "The Test Band").putLong(MediaMetadata.METADATA_KEY_DURATION, 214000).putBitmap(MediaMetadata.METADATA_KEY_ALBUM_ART, art("G", 0xFFFF9F0A, 0xFFFF375F)).build());
            player.setCallback(new MediaSession.Callback() {
                @Override public void onPlay() { say("music play"); plays = true; music(); }
                @Override public void onPause() { say("music pause"); plays = false; music(); }
                @Override public void onSkipToNext() { say("music next"); at = 0; music(); }
                @Override public void onSkipToPrevious() { say("music back"); at = 0; music(); }
                @Override public void onSeekTo(long to) { say("music seek " + to); at = to; music(); }
            });
            player.setActive(true);
        }
        player.setPlaybackState(new PlaybackState.Builder().setActions(PlaybackState.ACTION_PLAY | PlaybackState.ACTION_PAUSE | PlaybackState.ACTION_SKIP_TO_NEXT | PlaybackState.ACTION_SKIP_TO_PREVIOUS | PlaybackState.ACTION_SEEK_TO).setState(plays ? PlaybackState.STATE_PLAYING : PlaybackState.STATE_PAUSED, at, plays ? 1 : 0).build());
    }
}