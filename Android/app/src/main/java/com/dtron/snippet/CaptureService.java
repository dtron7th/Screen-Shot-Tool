package com.dtron.snippet;

import android.Manifest;
import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.Context;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.content.pm.ServiceInfo;
import android.content.res.Configuration;
import android.database.ContentObserver;
import android.database.Cursor;
import android.graphics.Bitmap;
import android.graphics.Color;
import android.graphics.PixelFormat;
import android.graphics.Point;
import android.graphics.Rect;
import android.graphics.drawable.Icon;
import android.hardware.display.DisplayManager;
import android.hardware.display.VirtualDisplay;
import android.media.Image;
import android.media.ImageReader;
import android.media.MediaRecorder;
import android.media.projection.MediaProjection;
import android.media.projection.MediaProjectionManager;
import android.net.Uri;
import android.os.Build;
import android.os.Handler;
import android.os.IBinder;
import android.os.Looper;
import android.os.SystemClock;
import android.provider.MediaStore;
import android.provider.Settings;
import android.util.DisplayMetrics;
import android.view.Gravity;
import android.view.MotionEvent;
import android.view.View;
import android.view.WindowManager;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.TextView;
import android.widget.Toast;

import java.io.File;
import java.nio.ByteBuffer;

/**
 * The floating capture ribbon and everything it does: screenshots, screen recording (with Pause / Stop), and the
 * Edit / Close prompt after every screenshot — including ones taken with the tablet's own Power + Volume-down.
 * Runs as a foreground service so the ribbon can float over other apps.
 */
public final class CaptureService extends Service {
    static final String ACT_RIBBON = "ribbon", ACT_PROJECTION = "projection", ACT_SHOT = "shot", ACT_RECORD = "record",
            ACT_COLOR = "color", ACT_TEXT = "text", ACT_PAUSE = "pause", ACT_STOP_REC = "stoprec", ACT_PROMPT = "prompt",
            ACT_QUIT = "quit", ACT_HIDE = "hide", ACT_SNIP = "snip";
    static final String CH = "capture";
    static final int NOTE = 11;

    static CaptureService running;

    final Handler ui = new Handler(Looper.getMainLooper());
    WindowManager wm;
    MediaProjection projection;
    VirtualDisplay vd;
    ImageReader reader;
    int capW, capH, capDpi;

    MediaRecorder recorder;
    File recFile;
    boolean recPaused, recMic;
    long recStart, recDone;      // timer: time recorded before the current stretch, and when the stretch began

    LinearLayout ribbon;
    WindowManager.LayoutParams ribbonLp;
    View prompt;
    ContentObserver watcher;
    long lastPromptId = -1;

    // ---------------- lifecycle ----------------
    @Override public IBinder onBind(Intent i) { return null; }

    @Override public void onCreate() {
        super.onCreate();
        running = this;
        wm = (WindowManager) getSystemService(WINDOW_SERVICE);
        NotificationManager nm = getSystemService(NotificationManager.class);
        NotificationChannel ch = new NotificationChannel(CH, "Capture ribbon", NotificationManager.IMPORTANCE_LOW);
        ch.setShowBadge(false);
        nm.createNotificationChannel(ch);
        goForeground(false, false);
        startWatching();
    }

    @Override public void onDestroy() {
        running = null;
        stopRecording(false);
        releaseProjection();
        removeRibbon();
        removePrompt();
        if (watcher != null) getContentResolver().unregisterContentObserver(watcher);
        super.onDestroy();
    }

    @Override public int onStartCommand(Intent i, int flags, int id) {
        String a = i == null ? ACT_RIBBON : i.getAction() == null ? ACT_RIBBON : i.getAction();
        switch (a) {
            case ACT_PROJECTION:
                goForeground(true, false);   // must come before getMediaProjection on Android 14
                MediaProjectionManager m = (MediaProjectionManager) getSystemService(MEDIA_PROJECTION_SERVICE);
                try {
                    projection = m.getMediaProjection(i.getIntExtra("code", 0), (Intent) i.getParcelableExtra("data"));
                } catch (Exception e) { projection = null; }
                if (projection == null) { toast("Screen capture wasn't allowed"); break; }
                projection.registerCallback(new MediaProjection.Callback() {
                    @Override public void onStop() {
                        // Android ended the capture session (status-bar chip tapped, or another app took over)
                        ui.post(() -> { releaseProjection(); stopRecording(true); });
                    }
                }, ui);
                setupDisplay();
                String then = i.getStringExtra(ProjectionActivity.EXTRA_THEN);
                if (then != null) ui.postDelayed(() -> run(then), 350);
                break;
            case ACT_SHOT: case ACT_SNIP: case ACT_RECORD: case ACT_COLOR: case ACT_TEXT:
                run(a); break;
            case ACT_PAUSE: pauseResume(); break;
            case ACT_STOP_REC: stopRecording(true); break;
            case ACT_PROMPT:
                showPrompt(Uri.parse(i.getStringExtra("uri")), i.getStringExtra("title")); break;
            case ACT_HIDE: removeRibbon(); Store.setFlag(this, "ribbon", false); break;
            case ACT_QUIT: stopSelf(); return START_NOT_STICKY;
            default:
                if (Store.flag(this, "ribbon", true)) showRibbon();
        }
        return START_STICKY;
    }

    @Override public void onConfigurationChanged(Configuration c) {
        super.onConfigurationChanged(c);
        if (projection != null && recorder == null) ui.postDelayed(this::setupDisplay, 400);   // turned the tablet: match the new size
        if (ribbon != null) ui.postDelayed(this::keepRibbonOnScreen, 300);
    }

    void goForeground(boolean capture, boolean mic) {
        Intent open = new Intent(this, MainActivity.class).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
        Notification.Builder b = new Notification.Builder(this, CH)
                .setSmallIcon(android.R.drawable.ic_menu_camera)
                .setContentTitle(recorder != null ? "Recording the screen" : "Sozin Snippet Tool")
                .setContentText(recorder != null ? "Stop or pause from the recording ribbon" : "Ribbon ready · tap to open")
                .setOngoing(true)
                .setContentIntent(PendingIntent.getActivity(this, 1, open, PendingIntent.FLAG_IMMUTABLE))
                .addAction(new Notification.Action.Builder(Icon.createWithResource(this, android.R.drawable.ic_menu_camera), "Screenshot", svc(ACT_SHOT, 2)).build());
        if (recorder != null) b.addAction(new Notification.Action.Builder(Icon.createWithResource(this, android.R.drawable.ic_media_pause), "Stop", svc(ACT_STOP_REC, 3)).build());
        b.addAction(new Notification.Action.Builder(Icon.createWithResource(this, android.R.drawable.ic_menu_close_clear_cancel), "Quit", svc(ACT_QUIT, 4)).build());
        int type = 0;
        if (Build.VERSION.SDK_INT >= 29) {
            type = Build.VERSION.SDK_INT >= 34 ? ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE : 0;
            if (capture || projection != null) type |= ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PROJECTION;
            if (mic && Build.VERSION.SDK_INT >= 30) type |= ServiceInfo.FOREGROUND_SERVICE_TYPE_MICROPHONE;
            if (type == 0) type = ServiceInfo.FOREGROUND_SERVICE_TYPE_MANIFEST;
            try { startForeground(NOTE, b.build(), type); }
            catch (Exception e) {
                // e.g. the capture permission just ended: carry on as the plain ribbon service
                int plain = Build.VERSION.SDK_INT >= 34 ? ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE : ServiceInfo.FOREGROUND_SERVICE_TYPE_MANIFEST;
                startForeground(NOTE, b.build(), plain);
            }
        } else startForeground(NOTE, b.build());
    }

    PendingIntent svc(String act, int code) {
        return PendingIntent.getService(this, code, new Intent(this, CaptureService.class).setAction(act), PendingIntent.FLAG_IMMUTABLE);
    }

    void toast(String s) { Toast.makeText(this, s, Toast.LENGTH_SHORT).show(); }

    // ---------------- screen capture ----------------
    void screenSize() {
        DisplayMetrics dm = new DisplayMetrics();
        if (Build.VERSION.SDK_INT >= 30) {
            Rect r = wm.getMaximumWindowMetrics().getBounds();
            capW = r.width(); capH = r.height();
            capDpi = getResources().getDisplayMetrics().densityDpi;
        } else {
            wm.getDefaultDisplay().getRealMetrics(dm);
            capW = dm.widthPixels; capH = dm.heightPixels; capDpi = dm.densityDpi;
        }
    }

    void setupDisplay() {
        if (projection == null) return;
        screenSize();
        if (reader != null) reader.close();
        reader = ImageReader.newInstance(capW, capH, PixelFormat.RGBA_8888, 2);
        if (vd == null)
            vd = projection.createVirtualDisplay("SozinSnippet", capW, capH, capDpi, DisplayManager.VIRTUAL_DISPLAY_FLAG_AUTO_MIRROR, reader.getSurface(), null, ui);
        else { vd.resize(capW, capH, capDpi); vd.setSurface(reader.getSurface()); }
    }

    void releaseProjection() {
        if (vd != null) { vd.release(); vd = null; }
        if (reader != null) { reader.close(); reader = null; }
        if (projection != null) { try { projection.stop(); } catch (Exception ignored) { } projection = null; }
    }

    /** Runs a ribbon action; asks for screen-capture permission first if this session doesn't have it yet. */
    void run(String what) {
        if (ACT_RECORD.equals(what) && recorder != null) { stopRecording(true); return; }
        if (projection == null) {
            startActivity(new Intent(this, ProjectionActivity.class).putExtra(ProjectionActivity.EXTRA_THEN, what).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK));
            return;
        }
        checkUpdates();
        if (ACT_RECORD.equals(what)) { startRecording(); return; }
        grab(what);
    }

    /** Hides our own windows, takes the next frame of the screen, then opens the snip / picker / extractor. */
    void grab(final String what) {
        setOverlaysVisible(false);
        ui.postDelayed(() -> {
            Bitmap b = latestFrame(0);
            setOverlaysVisible(true);
            if (b == null) { toast("Couldn't capture the screen"); return; }
            Store.shot = b;
            String area = Store.str(this, "area", "full");
            if (ACT_SHOT.equals(what) && "full".equals(area)) {
                Uri u = Store.savePicture(this, b, "Screenshot " + Store.stamp());
                Store.shotUri = u;
                if (u != null) showPrompt(u, "Screenshot saved");
                return;
            }
            Intent s = new Intent(this, SnipActivity.class).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_NO_ANIMATION);
            s.putExtra("mode", ACT_SHOT.equals(what) || ACT_SNIP.equals(what) ? "rect" : what);
            startActivity(s);
        }, 260);
    }

    Bitmap latestFrame(int tries) {
        Image img = null;
        try {
            img = reader == null ? null : reader.acquireLatestImage();
            if (img == null) {
                if (tries < 8) { SystemClock.sleep(60); return latestFrame(tries + 1); }
                return null;
            }
            Image.Plane pl = img.getPlanes()[0];
            ByteBuffer buf = pl.getBuffer();
            int ps = pl.getPixelStride(), rs = pl.getRowStride(), w = img.getWidth(), h = img.getHeight();
            Bitmap padded = Bitmap.createBitmap(rs / ps, h, Bitmap.Config.ARGB_8888);
            padded.copyPixelsFromBuffer(buf);
            Bitmap b = Bitmap.createBitmap(padded, 0, 0, w, h);
            if (b != padded) padded.recycle();
            return b.isMutable() ? b : b.copy(Bitmap.Config.ARGB_8888, true);
        } catch (Exception e) {
            return null;
        } finally {
            if (img != null) img.close();
        }
    }

    // ---------------- recording ----------------
    void startRecording() {
        if (recorder != null) return;
        recMic = Store.flag(this, "mic", true) && checkSelfPermission(Manifest.permission.RECORD_AUDIO) == PackageManager.PERMISSION_GRANTED;
        screenSize();
        // Most tablet video encoders top out around 1920 px on the long side: scale to fit, keep even sizes
        float k = Math.min(1f, 1920f / Math.max(capW, capH));
        int w = Math.round(capW * k) & ~1, h = Math.round(capH * k) & ~1;
        try {
            recFile = new File(getCacheDir(), "recording.mp4");
            MediaRecorder r = Build.VERSION.SDK_INT >= 31 ? new MediaRecorder(this) : new MediaRecorder();
            if (recMic) r.setAudioSource(MediaRecorder.AudioSource.MIC);
            r.setVideoSource(MediaRecorder.VideoSource.SURFACE);
            r.setOutputFormat(MediaRecorder.OutputFormat.MPEG_4);
            r.setVideoEncoder(MediaRecorder.VideoEncoder.H264);
            if (recMic) { r.setAudioEncoder(MediaRecorder.AudioEncoder.AAC); r.setAudioEncodingBitRate(160000); r.setAudioSamplingRate(48000); }
            r.setVideoSize(w, h);
            r.setVideoFrameRate(30);
            r.setVideoEncodingBitRate(Math.max(4000000, w * h * 4));
            r.setOutputFile(recFile.getAbsolutePath());
            r.prepare();
            recorder = r;
            goForeground(true, recMic);
            vd.resize(w, h, capDpi);
            vd.setSurface(r.getSurface());
            r.start();
            recPaused = false; recDone = 0; recStart = SystemClock.elapsedRealtime();
            ribbonRecording(true);
            toast(recMic ? "Recording the screen with the microphone" : "Recording the screen");
        } catch (Exception e) {
            if (recorder != null) { try { recorder.release(); } catch (Exception ignored) { } }
            recorder = null;
            setupDisplay();
            toast("Couldn't start recording: " + e.getMessage());
        }
    }

    long recordedMs() { return recDone + (recPaused || recorder == null ? 0 : SystemClock.elapsedRealtime() - recStart); }

    void pauseResume() {
        if (recorder == null) return;
        try {
            if (!recPaused) { recorder.pause(); recDone += SystemClock.elapsedRealtime() - recStart; recPaused = true; }
            else { recorder.resume(); recStart = SystemClock.elapsedRealtime(); recPaused = false; }
        } catch (Exception e) { toast("Couldn't " + (recPaused ? "resume" : "pause")); }
        ribbonRecording(true);
    }

    /** Stops; when save is true asks where to put the video (Cancel keeps it in Movies › Sozin Snippets). */
    void stopRecording(boolean save) {
        if (recorder == null) return;
        boolean ok = true;
        try { recorder.stop(); } catch (Exception e) { ok = false; }   // stopping right after starting has no video yet
        recorder.release();
        recorder = null;
        if (projection != null) setupDisplay();
        goForeground(projection != null, false);
        ribbonRecording(false);
        if (!save) return;
        if (!ok || recFile == null || recFile.length() < 1024) { toast("The recording was too short to save"); return; }
        startActivity(new Intent(this, SaveVideoActivity.class).putExtra("file", recFile.getAbsolutePath())
                .addFlags(Intent.FLAG_ACTIVITY_NEW_TASK));
    }

    // ---------------- the floating ribbon ----------------
    boolean canOverlay() { return Settings.canDrawOverlays(this); }

    WindowManager.LayoutParams overlayParams(int w, int h) {
        WindowManager.LayoutParams lp = new WindowManager.LayoutParams(w, h, WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY,
                WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE | WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS, PixelFormat.TRANSLUCENT);
        lp.gravity = Gravity.TOP | Gravity.START;
        return lp;
    }

    void showRibbon() {
        if (!canOverlay()) return;
        if (ribbon == null) {
            ribbon = new LinearLayout(this);
            ribbon.setOrientation(LinearLayout.HORIZONTAL);
            ribbon.setGravity(Gravity.CENTER_VERTICAL);
            int p = Ui.dp(this, 8);
            ribbon.setPadding(p, p, p, p);
            ribbon.setBackground(Ui.round(0xF0202020, Ui.dp(this, 16)));
            ribbon.setElevation(Ui.dp(this, 8));
            ribbonLp = overlayParams(WindowManager.LayoutParams.WRAP_CONTENT, WindowManager.LayoutParams.WRAP_CONTENT);
            ribbonLp.x = Store.num(this, "rx", Ui.dp(this, 24));
            ribbonLp.y = Store.num(this, "ry", Ui.dp(this, 80));
            ribbonRecording(recorder != null);
            wm.addView(ribbon, ribbonLp);
        } else ribbon.setVisibility(View.VISIBLE);
    }

    void removeRibbon() {
        if (ribbon != null) { try { wm.removeView(ribbon); } catch (Exception ignored) { } ribbon = null; }
    }

    void setOverlaysVisible(boolean v) {
        if (ribbon != null) ribbon.setVisibility(v ? View.VISIBLE : View.INVISIBLE);
        if (prompt != null) prompt.setVisibility(v ? View.VISIBLE : View.INVISIBLE);
    }

    final Runnable tick = new Runnable() {
        @Override public void run() {
            if (recorder == null || ribbon == null) return;
            TextView t = ribbon.findViewWithTag("timer");
            if (t != null) {
                long s = recordedMs() / 1000;
                t.setText((recPaused ? "PAUSED  " : "REC  ") + (s >= 3600 ? (s / 3600) + ":" : "") + String.format("%02d:%02d", (s / 60) % 60, s % 60));
                t.setTextColor(recPaused ? Ui.ACCENT : Ui.TEXT);
            }
            View dot = ribbon.findViewWithTag("dot");
            if (dot != null) dot.setAlpha(recPaused ? 1f : (SystemClock.elapsedRealtime() / 500) % 2 == 0 ? 1f : 0.35f);
            ui.postDelayed(this, 500);
        }
    };

    /** Fills the ribbon: the capture tools, or while recording the recording tools (timer · pause · stop). */
    void ribbonRecording(boolean rec) {
        if (ribbon == null) return;
        ribbon.removeAllViews();
        View grip = Ui.iconButton(this, "grip", 40, "Drag to move", null);
        dragWith(grip);
        ribbon.addView(grip);
        int gap = Ui.dp(this, 6);
        if (rec) {
            View dot = new View(this);
            dot.setTag("dot");
            dot.setBackground(Ui.round(recPaused ? Ui.ACCENT : Ui.REC, Ui.dp(this, 6)));
            LinearLayout.LayoutParams dl = new LinearLayout.LayoutParams(Ui.dp(this, 12), Ui.dp(this, 12));
            dl.leftMargin = gap; dl.rightMargin = gap;
            ribbon.addView(dot, dl);
            TextView t = Ui.label(this, "REC  00:00", 16, Ui.TEXT, true);
            t.setTag("timer");
            t.setMinWidth(Ui.dp(this, 120));
            ribbon.addView(t);
            ribbon.addView(sep());
            ribbon.addView(Ui.circleButton(this, recPaused ? "play" : "pause", recPaused ? "Resume" : "Pause", 48, v -> pauseResume()), lp(gap));
            LinearLayout stop = Ui.circleButton(this, "stop", "Stop", 48, v -> stopRecording(true));
            stop.getChildAt(0).setBackground(Ui.pressable(Ui.REC, 0xFFF82838, Ui.dp(this, 24)));
            ribbon.addView(stop, lp(gap));
            ribbon.addView(sep());
            ImageView mic = new ImageView(this);
            mic.setImageDrawable(new Ui.IconDrawable(recMic ? "mic" : "micoff", recMic ? Ui.ACCENT : Ui.MUTED, 0.6f));
            ribbon.addView(mic, new LinearLayout.LayoutParams(Ui.dp(this, 36), Ui.dp(this, 36)));
            ui.removeCallbacks(tick);
            ui.post(tick);
        } else {
            ribbon.addView(Ui.circleButton(this, "camera", "Screenshot", 48, v -> run(ACT_SHOT)), lp(gap));
            ribbon.addView(Ui.circleButton(this, "record", "Record", 48, v -> run(ACT_RECORD)), lp(gap));
            ribbon.addView(sep());
            final String area = Store.str(this, "area", "full");
            ribbon.addView(Ui.circleButton(this, "full".equals(area) ? "full" : "rect", "full".equals(area) ? "Full screen" : "Free select", 48, v -> {
                Store.setStr(this, "area", "full".equals(Store.str(this, "area", "full")) ? "rect" : "full");
                ribbonRecording(false);
            }), lp(gap));
            ribbon.addView(sep());
            ribbon.addView(Ui.circleButton(this, "picker", "Color", 48, v -> run(ACT_COLOR)), lp(gap));
            ribbon.addView(Ui.circleButton(this, "textscan", "Text", 48, v -> run(ACT_TEXT)), lp(gap));
            ribbon.addView(Ui.circleButton(this, "pen", "Editor", 48, v -> openEditor(Store.shotUri)), lp(gap));
            ribbon.addView(sep());
            ribbon.addView(Ui.iconButton(this, "x", 40, "Hide the ribbon (open the app to bring it back)", v -> { removeRibbon(); Store.setFlag(this, "ribbon", false); }));
        }
    }

    LinearLayout.LayoutParams lp(int gap) {
        LinearLayout.LayoutParams l = new LinearLayout.LayoutParams(LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.WRAP_CONTENT);
        l.leftMargin = gap; l.rightMargin = gap;
        return l;
    }

    View sep() {
        View s = new View(this);
        s.setBackgroundColor(Ui.LINE);
        LinearLayout.LayoutParams l = new LinearLayout.LayoutParams(Ui.dp(this, 1), Ui.dp(this, 40));
        l.leftMargin = Ui.dp(this, 6); l.rightMargin = Ui.dp(this, 6);
        s.setLayoutParams(l);
        return s;
    }

    void dragWith(View handle) {
        handle.setOnTouchListener(new View.OnTouchListener() {
            float sx, sy; int ox, oy;
            @Override public boolean onTouch(View v, MotionEvent e) {
                if (ribbonLp == null) return false;
                switch (e.getActionMasked()) {
                    case MotionEvent.ACTION_DOWN: sx = e.getRawX(); sy = e.getRawY(); ox = ribbonLp.x; oy = ribbonLp.y; return true;
                    case MotionEvent.ACTION_MOVE:
                        ribbonLp.x = ox + Math.round(e.getRawX() - sx); ribbonLp.y = oy + Math.round(e.getRawY() - sy);
                        try { wm.updateViewLayout(ribbon, ribbonLp); } catch (Exception ignored) { }
                        return true;
                    case MotionEvent.ACTION_UP: case MotionEvent.ACTION_CANCEL:
                        keepRibbonOnScreen();
                        Store.setNum(CaptureService.this, "rx", ribbonLp.x); Store.setNum(CaptureService.this, "ry", ribbonLp.y);
                        return true;
                }
                return false;
            }
        });
    }

    void keepRibbonOnScreen() {
        if (ribbon == null || ribbonLp == null) return;
        screenSize();
        ribbonLp.x = Math.max(0, Math.min(capW - Math.max(1, ribbon.getWidth()), ribbonLp.x));
        ribbonLp.y = Math.max(0, Math.min(capH - Math.max(1, ribbon.getHeight()), ribbonLp.y));
        try { wm.updateViewLayout(ribbon, ribbonLp); } catch (Exception ignored) { }
    }

    void openEditor(Uri u) {
        Intent e = new Intent(this, EditorActivity.class).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
        if (u != null) e.setData(u);
        startActivity(e);
    }

    // ---------------- Edit / Close prompt after each screenshot ----------------
    void showPrompt(final Uri u, String title) {
        Store.shotUri = u;
        if (!canOverlay()) { openEditor(u); return; }
        removePrompt();
        LinearLayout card = new LinearLayout(this);
        card.setOrientation(LinearLayout.HORIZONTAL);
        card.setGravity(Gravity.CENTER_VERTICAL);
        int p = Ui.dp(this, 12);
        card.setPadding(p, p, p, p);
        card.setBackground(Ui.round(0xF2262626, Ui.dp(this, 16)));
        card.setElevation(Ui.dp(this, 10));
        ImageView th = new ImageView(this);
        th.setScaleType(ImageView.ScaleType.CENTER_CROP);
        try {
            Bitmap tb = Store.shot != null ? Bitmap.createScaledBitmap(Store.shot, Ui.dp(this, 96), Math.max(1, Ui.dp(this, 96) * Store.shot.getHeight() / Math.max(1, Store.shot.getWidth())), true) : null;
            if (tb != null) th.setImageBitmap(tb);
        } catch (Exception ignored) { }
        card.addView(th, new LinearLayout.LayoutParams(Ui.dp(this, 96), Ui.dp(this, 64)));
        LinearLayout col = new LinearLayout(this);
        col.setOrientation(LinearLayout.VERTICAL);
        col.setPadding(Ui.dp(this, 12), 0, Ui.dp(this, 12), 0);
        col.addView(Ui.label(this, title == null ? "Screenshot" : title, 15, Ui.TEXT, true));
        col.addView(Ui.label(this, "Edit it now?", 13, Ui.MUTED, false));
        card.addView(col);
        TextView close = Ui.pill(this, "Close", false, v -> removePrompt());
        TextView edit = Ui.pill(this, "Edit", true, v -> { removePrompt(); openEditor(u); });
        card.addView(close, lp(Ui.dp(this, 4)));
        card.addView(edit, lp(Ui.dp(this, 4)));
        th.setOnClickListener(v -> { removePrompt(); openEditor(u); });
        WindowManager.LayoutParams lp = overlayParams(WindowManager.LayoutParams.WRAP_CONTENT, WindowManager.LayoutParams.WRAP_CONTENT);
        lp.gravity = Gravity.BOTTOM | Gravity.END;
        lp.x = Ui.dp(this, 20); lp.y = Ui.dp(this, 40);
        prompt = card;
        try { wm.addView(card, lp); } catch (Exception e) { prompt = null; openEditor(u); return; }
        card.setAlpha(0f); card.setTranslationY(Ui.dp(this, 60));
        card.animate().alpha(1f).translationY(0).setDuration(450).setInterpolator(Ui.EASE).start();
        ui.removeCallbacks(hidePrompt);
        ui.postDelayed(hidePrompt, 8000);
    }

    final Runnable hidePrompt = this::removePrompt;

    void removePrompt() {
        if (prompt != null) { try { wm.removeView(prompt); } catch (Exception ignored) { } prompt = null; }
    }

    // ---------------- the tablet's own screenshots (Power + Volume-down) ----------------
    void startWatching() {
        if (watcher != null || !Store.flag(this, "watch", true)) return;
        String perm = Build.VERSION.SDK_INT >= 33 ? Manifest.permission.READ_MEDIA_IMAGES : Manifest.permission.READ_EXTERNAL_STORAGE;
        if (checkSelfPermission(perm) != PackageManager.PERMISSION_GRANTED) return;
        watcher = new ContentObserver(ui) {
            @Override public void onChange(boolean self, Uri uri) { ui.postDelayed(CaptureService.this::checkNewScreenshot, 700); }
        };
        getContentResolver().registerContentObserver(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, true, watcher);
    }

    void checkNewScreenshot() {
        String[] cols = Build.VERSION.SDK_INT >= 29
                ? new String[]{MediaStore.Images.Media._ID, MediaStore.Images.Media.DATE_ADDED, MediaStore.Images.Media.RELATIVE_PATH, MediaStore.Images.Media.DISPLAY_NAME}
                : new String[]{MediaStore.Images.Media._ID, MediaStore.Images.Media.DATE_ADDED, MediaStore.Images.Media.DATA, MediaStore.Images.Media.DISPLAY_NAME};
        String sel = Build.VERSION.SDK_INT >= 29 ? MediaStore.Images.Media.IS_PENDING + "=0" : null;
        try (Cursor c = getContentResolver().query(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, cols, sel, null, MediaStore.Images.Media.DATE_ADDED + " DESC")) {
            if (c == null || !c.moveToFirst()) return;
            long id = c.getLong(0), added = c.getLong(1);
            String path = (c.getString(2) == null ? "" : c.getString(2)) + "/" + (c.getString(3) == null ? "" : c.getString(3));
            if (id == lastPromptId || System.currentTimeMillis() / 1000 - added > 15) return;
            if (!path.toLowerCase().contains("screenshot") || path.contains(Store.FOLDER)) return;   // our own saves already prompt
            lastPromptId = id;
            Uri u = Uri.withAppendedPath(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, String.valueOf(id));
            Store.shot = null;
            showPrompt(u, "Screenshot");
        } catch (Exception ignored) { }
    }

    // ---------------- updates: checked on every capture ----------------
    void checkUpdates() {
        Updater.check(this, false, r -> startActivity(new Intent(this, MainActivity.class)
                .putExtra("update", true).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)), null);
    }
}
