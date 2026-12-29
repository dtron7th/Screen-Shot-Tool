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
 * The Capture ribbon (same layout as the Windows app) and everything it does: screenshots, screen recording (with Pause / Stop), and the
 * Edit / Close prompt after every screenshot — including ones taken with the tablet's own Power + Volume-down.
 * Runs as a foreground service so the ribbon can float over other apps.
 */
public final class CaptureService extends Service {
    static final String ACT_RIBBON = "ribbon", ACT_PROJECTION = "projection", ACT_SHOT = "shot", ACT_RECORD = "record",
            ACT_COLOR = "color", ACT_TEXT = "text", ACT_PAUSE = "pause", ACT_STOP_REC = "stoprec", ACT_PROMPT = "prompt",
            ACT_QUIT = "quit", ACT_HIDE = "hide", ACT_SNIP = "snip",
            ACT_FREE = "free", ACT_TOGGLE = "toggle", ACT_OPEN = "open";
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
            case ACT_SHOT: case ACT_SNIP: case ACT_FREE: case ACT_RECORD: case ACT_COLOR: case ACT_TEXT:
                run(a); break;
            case ACT_PAUSE: pauseResume(); break;
            case ACT_STOP_REC: stopRecording(true); break;
            case ACT_PROMPT:
                showPrompt(Uri.parse(i.getStringExtra("uri")), i.getStringExtra("title")); break;
            case ACT_TOGGLE: toggleRibbon(); break;
            case ACT_OPEN: showRibbon(); break;
            case ACT_HIDE: Store.setFlag(this, "ribbon", false); updateBubble(); break;
            case ACT_QUIT: stopSelf(); return START_NOT_STICKY;
            default:
                updateBubble();
        }
        return START_STICKY;
    }

    @Override public void onConfigurationChanged(Configuration c) {
        super.onConfigurationChanged(c);
        if (projection != null && recorder == null) ui.postDelayed(this::setupDisplay, 400);   // turned the tablet: match the new size
        if (ribbon != null) ui.postDelayed(this::keepRibbonOnScreen, 300);
        if (bubble != null) { removeBubble(); ui.postDelayed(this::updateBubble, 300); }
    }

    void goForeground(boolean capture, boolean mic) {
        Intent open = new Intent(this, MainActivity.class).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
        Notification.Builder b = new Notification.Builder(this, CH)
                .setSmallIcon(android.R.drawable.ic_menu_camera)
                .setContentTitle(recorder != null ? "Recording the screen" : "Sozin Snippet Tool")
                .setContentText(recorder != null ? "Stop or pause from the recording ribbon" : KeyService.isOn() ? KeyService.name(this) + " opens the Capture ribbon" : "Tap Ribbon to open the Capture ribbon")
                .setOngoing(true)
                .setContentIntent(PendingIntent.getActivity(this, 1, open, PendingIntent.FLAG_IMMUTABLE))
                .addAction(new Notification.Action.Builder(Icon.createWithResource(this, android.R.drawable.ic_menu_crop), "Ribbon", svc(ACT_TOGGLE, 5)).build())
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
        if (reader != null) { synchronized (frameLock) { if (held != null) { held.close(); held = null; } } reader.close(); }
        if (frames == null) { frames = new android.os.HandlerThread("SozinFrames"); frames.start(); frameHandler = new android.os.Handler(frames.getLooper()); }
        reader = ImageReader.newInstance(capW, capH, PixelFormat.RGBA_8888, 3);
        // Always hold on to the newest frame. The screen only sends a frame when something changes, so without this
        // a capture right after switching programs could find no frame (or an old one) and fail.
        final ImageReader r0 = reader;
        reader.setOnImageAvailableListener(rd -> {
            Image img;
            try { img = rd.acquireLatestImage(); } catch (Exception e) { return; }
            if (img == null) return;
            synchronized (frameLock) {
                if (reader != r0) { img.close(); return; }
                if (held != null) held.close();
                held = img;
                heldAt = SystemClock.uptimeMillis();
            }
        }, frameHandler);
        if (vd == null)
            vd = projection.createVirtualDisplay("SozinSnippet", capW, capH, capDpi, DisplayManager.VIRTUAL_DISPLAY_FLAG_AUTO_MIRROR, reader.getSurface(), null, ui);
        else { vd.resize(capW, capH, capDpi); vd.setSurface(reader.getSurface()); }
    }

    void releaseProjection() {
        synchronized (frameLock) { if (held != null) { held.close(); held = null; } }
        if (vd != null) { vd.release(); vd = null; }
        if (reader != null) { reader.close(); reader = null; }
        if (projection != null) { try { projection.stop(); } catch (Exception ignored) { } projection = null; }
    }

    /** Runs a ribbon action; asks for screen-capture permission first if this session doesn't have it yet. */
    void run(String what) {
        if (ACT_RECORD.equals(what) && recorder != null) { stopRecording(true); return; }
        if (!ACT_RECORD.equals(what) && KeyService.canShoot()) {
            // the keyboard-shortcut service can take screenshots itself: no "start recording" prompt needed
            checkUpdates();
            setOverlaysVisible(false);
            ui.postDelayed(() -> {
                KeyService ks = KeyService.on;
                if (ks == null) { setOverlaysVisible(true); runWithProjection(what); return; }
                ks.shoot((b, secure) -> {
                    setOverlaysVisible(true);
                    if (b != null && !isBlack(b)) { handleShot(what, b); return; }
                    if (secure) { toast("That app blocks screenshots, so it can't be captured"); return; }
                    runWithProjection(what);
                });
            }, 260);
            return;
        }
        runWithProjection(what);
    }

    void runWithProjection(String what) {
        if (projection == null) {
            startActivity(new Intent(this, ProjectionActivity.class).putExtra(ProjectionActivity.EXTRA_THEN, what).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK));
            return;
        }
        checkUpdates();
        if (ACT_RECORD.equals(what)) { startRecording(); return; }
        grab(what);
    }

    /** Hides our own windows, takes the next frame of the screen, then opens the snip / picker / extractor. */
    void grab(final String what) { grab(what, false); }

    void grab(final String what, final boolean retried) {
        setOverlaysVisible(false);
        final long hiddenAt = SystemClock.uptimeMillis();
        new Thread(() -> {
            // wait for a frame drawn after our buttons were hidden (up to about a second); a still screen sends none,
            // and then the newest frame we have is already what's on screen
            long until = hiddenAt + 1000;
            while (SystemClock.uptimeMillis() < until) {
                synchronized (frameLock) { if (held != null && heldAt > hiddenAt + 120) break; }
                SystemClock.sleep(40);
            }
            final Bitmap b = latestFrame(0);
            ui.post(() -> {
                setOverlaysVisible(true);
                if (b == null || isBlack(b)) { captureFailed(what, retried, b != null); return; }
                handleShot(what, b);
            });
        }, "SozinGrab").start();
    }

    long askedAgainAt;

    /** Black or missing picture: Android stopped the screen share (or it was set to one app). Ask for a fresh share once. */
    void captureFailed(String what, boolean retried, boolean black) {
        if (!retried && SystemClock.uptimeMillis() - askedAgainAt > 30000) {
            askedAgainAt = SystemClock.uptimeMillis();
            releaseProjection();
            toast(black ? "The screen share showed black. Choose \"Entire screen\" and tap Start" : "The screen share stopped. Tap Start to capture again");
            startActivity(new Intent(this, ProjectionActivity.class).putExtra(ProjectionActivity.EXTRA_THEN, what).putExtra("retry", true).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK));
            return;
        }
        toast(black ? "That app blocks screen capture (it shows black)" : "Couldn't capture the screen");
    }

    /** True when a picture is (almost) all black: checks a grid of 24 x 24 points. */
    static boolean isBlack(Bitmap b) {
        int w = b.getWidth(), h = b.getHeight();
        if (w < 2 || h < 2) return true;
        for (int y = 0; y < 24; y++)
            for (int x = 0; x < 24; x++) {
                int c = b.getPixel(x * (w - 1) / 23, y * (h - 1) / 23);
                if (((c >> 16) & 255) > 10 || ((c >> 8) & 255) > 10 || (c & 255) > 10) return false;
            }
        return true;
    }

    /** Screenshot (whole screen) saves at once and shows Edit / Close; the snip pill follows the snipping area. */
    void handleShot(String what, Bitmap b) {
        Store.shot = b;
        boolean full = ACT_SHOT.equals(what) || (ACT_SNIP.equals(what) && "full".equals(area()));
        if (full) {
            Uri u = Store.savePicture(this, b, "Screenshot " + Store.stamp());
            Store.shotUri = u;
            if (u != null) showPrompt(u, "Screenshot saved"); else toast("Couldn't save the screenshot");
            return;
        }
        Intent s = new Intent(this, SnipActivity.class).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_NO_ANIMATION);
        s.putExtra("mode", ACT_SNIP.equals(what) || ACT_FREE.equals(what) ? "rect" : what);
        startActivity(s);
    }

    final Object frameLock = new Object();
    Image held;
    long heldAt;
    android.os.HandlerThread frames;
    android.os.Handler frameHandler;

    /** The newest frame of the screen as a bitmap, or null if there is none yet. */
    Bitmap latestFrame(int tries) {
        for (int t = tries; t < 10; t++) {
            synchronized (frameLock) { if (held != null) break; }
            SystemClock.sleep(60);
        }
        synchronized (frameLock) {
            if (held == null) return null;
            try {
                Image.Plane pl = held.getPlanes()[0];
                ByteBuffer buf = pl.getBuffer();
                buf.rewind();
                int ps = pl.getPixelStride(), rs = pl.getRowStride(), w = held.getWidth(), h = held.getHeight();
                Bitmap padded = Bitmap.createBitmap(rs / ps, h, Bitmap.Config.ARGB_8888);
                padded.copyPixelsFromBuffer(buf);
                Bitmap b = Bitmap.createBitmap(padded, 0, 0, w, h);
                if (b != padded) padded.recycle();
                return b.isMutable() ? b : b.copy(Bitmap.Config.ARGB_8888, true);
            } catch (Exception e) {
                return null;
            }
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

    // ---------------- the Capture ribbon (laid out like the Windows app) and the floating button ----------------
    static final int CORAL = 0xFFFF6B5B;
    View bubble;
    WindowManager.LayoutParams bubbleLp;
    boolean ribbonShown;
    android.widget.PopupWindow areaMenu;

    boolean canOverlay() { return Settings.canDrawOverlays(this); }
    boolean pinned() { return Store.flag(this, "pinned", false); }
    /** Thin bar (default, like the Windows thin bar along the top) or the bigger Game Bar panel. */
    boolean thin() { return Store.flag(this, "thin", true); }
    String kx() { return thin() ? "tx" : "rx"; }
    String ky() { return thin() ? "ty" : "ry"; }
    int statusBar() {
        int id = getResources().getIdentifier("status_bar_height", "dimen", "android");
        return id > 0 ? getResources().getDimensionPixelSize(id) : dp(24);
    }

    /** Settings changed (thin / panel): redraw it in place, at that layout's own spot. */
    void relayoutRibbon() {
        if (ribbon == null) return;
        hideRibbon(false);
        showRibbon();
    }
    String area() { return Store.str(this, "area", "full"); }
    int dp(float v) { return Ui.dp(this, v); }

    WindowManager.LayoutParams overlayParams(int w, int h) {
        WindowManager.LayoutParams lp = new WindowManager.LayoutParams(w, h, WindowManager.LayoutParams.TYPE_APPLICATION_OVERLAY,
                WindowManager.LayoutParams.FLAG_NOT_FOCUSABLE | WindowManager.LayoutParams.FLAG_LAYOUT_NO_LIMITS, PixelFormat.TRANSLUCENT);
        lp.gravity = Gravity.TOP | Gravity.START;
        return lp;
    }

    /** Fn+F1, the floating button and the notification all land here. */
    void toggleRibbon() { if (ribbon != null && ribbonShown) hideRibbon(true); else showRibbon(); }

    void showRibbon() {
        if (!canOverlay()) {
            toast("Allow \"Display over other apps\" for the ribbon");
            startActivity(new Intent(this, MainActivity.class).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK));
            return;
        }
        if (ribbon == null) {
            ribbon = new LinearLayout(this);
            ribbon.setOrientation(LinearLayout.VERTICAL);
            ribbonLp = overlayParams(WindowManager.LayoutParams.WRAP_CONTENT, WindowManager.LayoutParams.WRAP_CONTENT);
            ribbonLp.flags |= WindowManager.LayoutParams.FLAG_WATCH_OUTSIDE_TOUCH;
            ribbon.setOnTouchListener((v, e) -> {
                // a tap anywhere else closes it, like the Windows ribbon (not when pinned or recording)
                if (e.getActionMasked() == MotionEvent.ACTION_OUTSIDE && areaMenu == null && !pinned() && recorder == null) hideRibbon(true);
                return false;
            });
            buildRibbon();
            ribbonLp.x = Store.num(this, kx(), -1);
            ribbonLp.y = Store.num(this, ky(), -1);
            if (ribbonLp.x < 0) ribbonLp.x = 0;
            ribbon.setAlpha(0f);
            try { wm.addView(ribbon, ribbonLp); } catch (Exception e) { ribbon = null; return; }
            final boolean first = Store.num(this, kx(), -1) < 0;
            ribbon.post(() -> {
                if (ribbon == null) return;
                if (first) {   // thin bar: top middle of the screen, like Windows; panel: a little lower
                    screenSize();
                    ribbonLp.x = (capW - ribbon.getWidth()) / 2;
                    ribbonLp.y = thin() ? statusBar() + dp(6) : capH / 9;
                }
                keepRibbonOnScreen();
                animateIn();
            });
        } else { buildRibbon(); ribbon.setVisibility(View.VISIBLE); animateIn(); }
        ribbonShown = true;
        updateBubble();
    }

    void animateIn() {
        ribbon.setAlpha(0f); ribbon.setScaleX(0.94f); ribbon.setScaleY(0.94f);
        ribbon.animate().alpha(1f).scaleX(1f).scaleY(1f).setDuration(380).setInterpolator(Ui.EASE).start();
    }

    void hideRibbon(boolean animate) {
        if (areaMenu != null) { areaMenu.dismiss(); areaMenu = null; }
        ribbonShown = false;
        final View r = ribbon;
        ribbon = null;
        if (r != null) {
            Runnable gone = () -> { try { wm.removeView(r); } catch (Exception ignored) { } };
            if (animate) r.animate().alpha(0f).scaleX(0.96f).scaleY(0.96f).setDuration(160).withEndAction(gone).start();
            else gone.run();
        }
        updateBubble();
    }

    void removeRibbon() { hideRibbon(false); removeBubble(); }

    void setOverlaysVisible(boolean v) {
        if (areaMenu != null && !v) { areaMenu.dismiss(); areaMenu = null; }
        if (ribbon != null) ribbon.setVisibility(v ? View.VISIBLE : View.INVISIBLE);
        if (bubble != null) bubble.setVisibility(v ? View.VISIBLE : View.INVISIBLE);
        if (prompt != null) prompt.setVisibility(v ? View.VISIBLE : View.INVISIBLE);
    }

    /** Called when recording starts / stops / pauses: switch the ribbon between Capture and Recording. */
    void ribbonRecording(boolean rec) {
        if (rec && ribbon == null) { showRibbon(); return; }
        if (!rec && ribbon != null && !pinned()) { hideRibbon(true); return; }
        if (ribbon != null) buildRibbon();
    }

    final Runnable tick = new Runnable() {
        @Override public void run() {
            if (recorder == null || ribbon == null) return;
            TextView t = ribbon.findViewWithTag("timer");
            if (t != null) {
                long s = recordedMs() / 1000;
                t.setText((s >= 3600 ? (s / 3600) + ":" : "") + String.format("%02d:%02d", (s / 60) % 60, s % 60));
            }
            TextView st = ribbon.findViewWithTag("state");
            if (st != null) { st.setText(recPaused ? "Paused" : "Recording"); st.setTextColor(recPaused ? Ui.ACCENT : Ui.MUTED); }
            View dot = ribbon.findViewWithTag("dot");
            if (dot != null) dot.setAlpha(recPaused ? 1f : (SystemClock.elapsedRealtime() / 500) % 2 == 0 ? 1f : 0.3f);
            ui.postDelayed(this, 500);
        }
    };

    /** Header (title, pin, close) · body (the tools, or timer · pause · stop) · footer. */
    void buildRibbon() {
        if (ribbon == null) return;
        if (thin()) { buildThin(); return; }
        boolean rec = recorder != null;
        ribbon.removeAllViews();
        android.graphics.drawable.GradientDrawable bg = Ui.round(0xF21C1C1C, dp(18));
        bg.setStroke(Math.max(1, dp(1)), 0x30FFFFFF);
        ribbon.setBackground(bg);
        ribbon.setElevation(dp(14));
        ribbon.setClipToOutline(true);

        // ---- header (left: title · right: pin, close) ----
        android.widget.FrameLayout headBox = new android.widget.FrameLayout(this);
        LinearLayout head = row();
        head.setPadding(dp(16), dp(8), dp(6), dp(2));
        ImageView ti = new ImageView(this);
        ti.setImageDrawable(new Ui.IconDrawable(rec ? "record" : "camera", Ui.TEXT, 0.9f));
        head.addView(ti, new LinearLayout.LayoutParams(dp(18), dp(18)));
        TextView title = Ui.label(this, rec ? "Recording" : "Capture", 14, Ui.TEXT, true);
        title.setPadding(dp(10), 0, 0, 0);
        head.addView(title);
        if (KeyService.isOn()) {
            TextView k = Ui.label(this, "   " + KeyService.name(this), 11, Ui.MUTED, false);
            head.addView(k);
        }
        head.addView(gap(110));
        LinearLayout headR = row();
        final boolean pin = pinned();
        View pinB = Ui.iconButton(this, pin ? "pinned" : "pin", 38, pin ? "Unpin" : "Pin (keep open)", v -> { Store.setFlag(this, "pinned", !pinned()); buildRibbon(); });
        if (pin) ((Ui.IconDrawable) pinB.getForeground()).color = Ui.ACCENT;
        headR.addView(pinB);
        headR.addView(Ui.iconButton(this, "x", 38, "Close", v -> hideRibbon(true)));
        headBox.addView(head, new android.widget.FrameLayout.LayoutParams(-2, -2, Gravity.START | Gravity.CENTER_VERTICAL));
        headBox.addView(headR, new android.widget.FrameLayout.LayoutParams(-2, -2, Gravity.END | Gravity.CENTER_VERTICAL));
        dragWith(headBox);
        ribbon.addView(headBox, new LinearLayout.LayoutParams(-1, -2));

        // ---- body ----
        LinearLayout body = row();
        body.setPadding(dp(10), dp(12), dp(10), dp(14));
        body.setGravity(Gravity.TOP);
        if (rec) {
            LinearLayout timer = new LinearLayout(this);
            timer.setOrientation(LinearLayout.VERTICAL);
            timer.setMinimumWidth(dp(196));
            LinearLayout tr = row();
            View dot = new View(this);
            dot.setTag("dot");
            dot.setBackground(Ui.round(recPaused ? Ui.ACCENT : Ui.REC, dp(6)));
            tr.addView(dot, new LinearLayout.LayoutParams(dp(12), dp(12)));
            TextView t = Ui.label(this, "00:00", 30, Ui.TEXT, true);
            t.setTag("timer");
            t.setPadding(dp(12), 0, 0, 0);
            t.setTypeface(android.graphics.Typeface.create("sans-serif-medium", android.graphics.Typeface.NORMAL));
            tr.addView(t);
            timer.addView(tr);
            TextView st = Ui.label(this, recPaused ? "Paused" : "Recording", 12, Ui.MUTED, false);
            st.setTag("state");
            st.setPadding(dp(24), dp(2), 0, 0);
            timer.addView(st);
            TextView hint = Ui.label(this, KeyService.isOn() ? KeyService.name(this) + " hides this ribbon" : "", 11, Ui.MUTED, false);
            hint.setPadding(dp(24), dp(6), 0, 0);
            timer.addView(hint);
            body.addView(timer);
            body.addView(sep());
            body.addView(square(recPaused ? "play" : "pause", recPaused ? "Resume" : "Pause", false, v -> pauseResume()));
            body.addView(gap(2));
            body.addView(square("stop", "Stop", true, v -> stopRecording(true)));
            ui.removeCallbacks(tick);
            ui.post(tick);
        } else {
            body.addView(square("camera", "Screenshot", false, v -> act(ACT_SHOT)));
            body.addView(gap(2));
            body.addView(square("record", "Record", false, v -> act(ACT_RECORD)));
            body.addView(sep());
            body.addView(snipPill());
            body.addView(sep());
            body.addView(square("picker", "Color picker", false, v -> act(ACT_COLOR)));
            body.addView(gap(2));
            body.addView(square("textscan", "Text extractor", false, v -> act(ACT_TEXT)));
            body.addView(gap(2));
            body.addView(square("pen", "Editor", false, v -> { if (!pinned()) hideRibbon(false); openEditor(Store.shotUri); }));
        }
        ribbon.addView(body);

        // ---- footer ----
        View line = new View(this);
        line.setBackgroundColor(0x1FFFFFFF);
        ribbon.addView(line, new LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, Math.max(1, dp(1))));
        android.widget.FrameLayout footBox = new android.widget.FrameLayout(this);
        footBox.setPadding(dp(6), dp(4), dp(8), dp(6));
        LinearLayout foot = row();
        LinearLayout caps = row();
        caps.setPadding(dp(10), dp(6), dp(14), dp(6));
        caps.setBackground(Ui.pressable(0, Ui.HOVER, dp(10)));
        ImageView fi = new ImageView(this);
        fi.setImageDrawable(new Ui.IconDrawable("folder", Ui.TEXT, 0.9f));
        caps.addView(fi, new LinearLayout.LayoutParams(dp(20), dp(20)));
        TextView ct = Ui.label(this, "See my captures", 13, Ui.TEXT, true);
        ct.setPadding(dp(10), 0, 0, 0);
        caps.addView(ct);
        caps.setOnClickListener(v -> { if (!pinned() && recorder == null) hideRibbon(false); openCaptures(); });
        footBox.addView(caps, new android.widget.FrameLayout.LayoutParams(-2, -2, Gravity.START | Gravity.CENTER_VERTICAL));
        final boolean mic = Store.flag(this, "mic", true);
        View micB = Ui.iconButton(this, mic ? "mic" : "micoff", 38, mic ? "Microphone is on for recordings" : "Microphone is off for recordings", v -> {
            Store.setFlag(this, "mic", !Store.flag(this, "mic", true));
            if (Store.flag(this, "mic", true) && checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED)
                toast("Allow the microphone in the app first");
            buildRibbon();
        });
        if (!mic) ((Ui.IconDrawable) micB.getForeground()).color = Ui.MUTED;
        foot.addView(micB);
        foot.addView(Ui.iconButton(this, "gear", 38, "Settings", v -> {
            if (!pinned() && recorder == null) hideRibbon(false);
            startActivity(new Intent(this, MainActivity.class).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK));
        }));
        footBox.addView(foot, new android.widget.FrameLayout.LayoutParams(-2, -2, Gravity.END | Gravity.CENTER_VERTICAL));
        ribbon.addView(footBox, new LinearLayout.LayoutParams(-1, -2));
    }


    // ---------------- the thin bar (Windows "thin bar": one slim row of icon buttons along the top) ----------------
    void buildThin() {
        boolean rec = recorder != null;
        ribbon.removeAllViews();
        android.graphics.drawable.GradientDrawable bg = Ui.round(0xF21C1C1C, dp(12));
        bg.setStroke(Math.max(1, dp(1)), 0x30FFFFFF);
        ribbon.setBackground(bg);
        ribbon.setElevation(dp(12));
        ribbon.setClipToOutline(true);
        LinearLayout bar = row();
        bar.setPadding(dp(6), dp(5), dp(6), dp(5));

        View logo = tb("logo", "Sozin Snippet Tool — drag to move", null);
        ((Ui.IconDrawable) logo.getForeground()).color = Ui.TEXT;
        bar.addView(logo);
        dragWith(logo);
        bar.addView(tsep());
        if (rec) {
            View dot = new View(this);
            dot.setTag("dot");
            dot.setBackground(Ui.round(recPaused ? Ui.ACCENT : Ui.REC, dp(5)));
            LinearLayout.LayoutParams dl = new LinearLayout.LayoutParams(dp(10), dp(10));
            dl.leftMargin = dp(6);
            bar.addView(dot, dl);
            TextView t = Ui.label(this, "00:00", 15, Ui.TEXT, true);
            t.setTag("timer");
            t.setSingleLine(true);
            t.setPadding(dp(10), 0, 0, 0);
            bar.addView(t);
            TextView st = Ui.label(this, recPaused ? "Paused" : "Recording", 12, Ui.MUTED, false);
            st.setTag("state");
            st.setSingleLine(true);
            st.setPadding(dp(8), 0, dp(10), 0);
            st.setMinWidth(dp(84));
            bar.addView(st);
            bar.addView(tsep());
            bar.addView(tb(recPaused ? "play" : "pause", recPaused ? "Resume recording" : "Pause recording", v -> pauseResume()));
            bar.addView(tgap());
            View stop = tb("stop", "Stop and save the recording", v -> stopRecording(true));
            stop.setBackground(Ui.pressable(Ui.REC, 0xFFF0283A, dp(8)));
            bar.addView(stop);
            bar.addView(tsep());
            View micI = tb(recMic ? "mic" : "micoff", recMic ? "Recording the microphone" : "Microphone off", null);
            if (!recMic) ((Ui.IconDrawable) micI.getForeground()).color = Ui.MUTED;
            bar.addView(micI);
            if (KeyService.isOn()) {
                TextView h = Ui.label(this, KeyService.name(this) + " hides this", 11, Ui.MUTED, false);
                h.setSingleLine(true);
                h.setPadding(dp(6), 0, dp(8), 0);
                bar.addView(h);
            }
            ui.removeCallbacks(tick);
            ui.post(tick);
        } else {
            bar.addView(tb("camera", "Take a screenshot of the whole screen", v -> act(ACT_SHOT)));
            bar.addView(tgap());
            bar.addView(tb("record", "Record the screen", v -> act(ACT_RECORD)));
            bar.addView(tsep());
            bar.addView(thinPill());
            bar.addView(tsep());
            bar.addView(tb("picker", "Color picker — touch any pixel on screen", v -> act(ACT_COLOR)));
            bar.addView(tgap());
            bar.addView(tb("textscan", "Text extractor — copy text from anywhere on screen", v -> act(ACT_TEXT)));
            bar.addView(tgap());
            bar.addView(tb("pen", "Open the snippet editor", v -> { if (!pinned()) hideRibbon(false); openEditor(Store.shotUri); }));
            bar.addView(tsep());
            bar.addView(tb("folder", "See my captures", v -> { if (!pinned()) hideRibbon(false); openCaptures(); }));
            bar.addView(tgap());
            final boolean mic = Store.flag(this, "mic", true);
            View micB = tb(mic ? "mic" : "micoff", mic ? "Microphone is ON for recordings (tap to turn off)" : "Microphone is OFF for recordings (tap to turn on)", v -> {
                Store.setFlag(this, "mic", !Store.flag(this, "mic", true));
                if (Store.flag(this, "mic", true) && checkSelfPermission(Manifest.permission.RECORD_AUDIO) != PackageManager.PERMISSION_GRANTED)
                    toast("Allow the microphone in the app first");
                buildRibbon();
            });
            if (!mic) ((Ui.IconDrawable) micB.getForeground()).color = Ui.MUTED;
            bar.addView(micB);
            bar.addView(tgap());
            bar.addView(tb("gear", "Settings", v -> {
                if (!pinned()) hideRibbon(false);
                startActivity(new Intent(this, MainActivity.class).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK));
            }));
            bar.addView(tgap());
            final boolean pin = pinned();
            View pinB = tb(pin ? "pinned" : "pin", pin ? "Unpin" : "Pin (keep open)", v -> { Store.setFlag(this, "pinned", !pinned()); buildRibbon(); });
            if (pin) ((Ui.IconDrawable) pinB.getForeground()).color = Ui.ACCENT;
            bar.addView(pinB);
            bar.addView(tgap());
            bar.addView(tb("x", "Close", v -> hideRibbon(true)));
        }
        ribbon.addView(bar);
    }

    /** Thin-bar button: 34dp, icon only; long-press (or hover with a mouse) shows what it does. */
    View tb(String icon, String tip, View.OnClickListener click) {
        View b = new View(this);
        b.setBackground(Ui.pressable(0x00000000, Ui.HOVER, dp(8)));
        b.setForeground(new Ui.IconDrawable(icon, Ui.TEXT, "record".equals(icon) ? 0.68f : 0.6f));
        b.setContentDescription(tip);
        if (Build.VERSION.SDK_INT >= 26) b.setTooltipText(tip);
        if (click != null) b.setOnClickListener(click);
        b.setLayoutParams(new LinearLayout.LayoutParams(dp(34), dp(34)));
        return b;
    }

    View tgap() { View v = new View(this); v.setLayoutParams(new LinearLayout.LayoutParams(dp(4), 1)); return v; }

    View tsep() {
        View s = new View(this);
        s.setBackgroundColor(Ui.LINE);
        LinearLayout.LayoutParams l = new LinearLayout.LayoutParams(Math.max(1, dp(1)), dp(22));
        l.leftMargin = dp(7); l.rightMargin = dp(7);
        s.setLayoutParams(l);
        return s;
    }

    /** Thin-bar snip pill: area icon + name (tap to snip) and ▾ for the area menu. */
    View thinPill() {
        final LinearLayout pill = row();
        android.graphics.drawable.GradientDrawable pbg = Ui.round(Ui.CIRCLE, dp(8));
        pbg.setStroke(Math.max(1, dp(1)), Ui.LINE);
        pill.setBackground(pbg);
        pill.setClipToOutline(true);
        boolean full = "full".equals(area());
        LinearLayout main = row();
        main.setPadding(dp(10), 0, dp(8), 0);
        main.setBackground(Ui.pressable(0, Ui.HOVER, 0));
        ImageView mi = new ImageView(this);
        mi.setImageDrawable(new Ui.IconDrawable(full ? "full" : "rect", Ui.TEXT, 0.92f));
        main.addView(mi, new LinearLayout.LayoutParams(dp(18), dp(18)));
        TextView mt = Ui.label(this, full ? "Full screen" : "Free select", 13, Ui.TEXT, false);
        mt.setSingleLine(true);
        mt.setPadding(dp(8), 0, 0, 0);
        main.addView(mt);
        main.setOnClickListener(v -> act(ACT_SNIP));
        main.setContentDescription("Snip: " + (full ? "Full screen" : "Free select"));
        if (Build.VERSION.SDK_INT >= 26) main.setTooltipText("Snip: " + (full ? "Full screen" : "Free select") + "   (use ▾ to change the area)");
        pill.addView(main, new LinearLayout.LayoutParams(LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.MATCH_PARENT));
        View div = new View(this);
        div.setBackgroundColor(Ui.LINE);
        pill.addView(div, new LinearLayout.LayoutParams(Math.max(1, dp(1)), dp(18)));
        View chev = new View(this);
        chev.setBackground(Ui.pressable(0, Ui.HOVER, 0));
        chev.setForeground(new Ui.IconDrawable("chevron", Ui.TEXT, 0.55f));
        chev.setContentDescription("Choose the snipping area");
        if (Build.VERSION.SDK_INT >= 26) chev.setTooltipText("Choose the snipping area");
        chev.setOnClickListener(v -> showAreaMenu(pill));
        pill.addView(chev, new LinearLayout.LayoutParams(dp(30), LinearLayout.LayoutParams.MATCH_PARENT));
        pill.setLayoutParams(new LinearLayout.LayoutParams(LinearLayout.LayoutParams.WRAP_CONTENT, dp(34)));
        main.setMinimumWidth(dp(145));
        return pill;
    }

    /** A ribbon tool: closes the ribbon (unless pinned) and runs it. */
    void act(String what) {
        if (!pinned()) hideRibbon(false);
        run(what);
    }

    /** The Windows ribbon's rounded-square button with its caption underneath. */
    LinearLayout square(String icon, String caption, boolean live, View.OnClickListener click) {
        LinearLayout col = new LinearLayout(this);
        col.setOrientation(LinearLayout.VERTICAL);
        col.setGravity(Gravity.CENTER_HORIZONTAL);
        View b = new View(this);
        int r = dp(13);
        if (live) b.setBackground(Ui.pressable(Ui.REC, 0xFFF0283A, r));
        else {
            android.graphics.drawable.StateListDrawable sl = new android.graphics.drawable.StateListDrawable();
            android.graphics.drawable.GradientDrawable n = Ui.round(Ui.CIRCLE, r), pr = Ui.round(Ui.HOVER, r);
            n.setStroke(Math.max(1, dp(1)), Ui.LINE); pr.setStroke(Math.max(1, dp(1)), Ui.LINE);
            sl.addState(new int[]{android.R.attr.state_pressed}, pr);
            sl.addState(new int[]{}, n);
            b.setBackground(sl);
        }
        b.setForeground(new Ui.IconDrawable(icon, Ui.TEXT, "record".equals(icon) ? 0.46f : 0.42f));
        b.setOnClickListener(click);
        b.setContentDescription(caption);
        col.addView(b, new LinearLayout.LayoutParams(dp(58), dp(58)));
        TextView t = Ui.label(this, caption, 11.5f, live ? 0xFFE8E8E8 : Ui.MUTED, false);
        t.setGravity(Gravity.CENTER);
        t.setSingleLine(true);
        t.setMinWidth(dp(80));
        t.setPadding(dp(4), 0, dp(4), 0);
        LinearLayout.LayoutParams tl = new LinearLayout.LayoutParams(LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.WRAP_CONTENT);
        tl.topMargin = dp(8);
        col.addView(t, tl);
        return col;
    }

    /** Snip pill: the snipping area's icon and name (tap to snip) plus ▾ to choose the area. */
    View snipPill() {
        LinearLayout col = new LinearLayout(this);
        col.setOrientation(LinearLayout.VERTICAL);
        col.setGravity(Gravity.CENTER_HORIZONTAL);
        final LinearLayout pill = row();
        android.graphics.drawable.GradientDrawable pbg = Ui.round(Ui.CIRCLE, dp(13));
        pbg.setStroke(Math.max(1, dp(1)), Ui.LINE);
        pill.setBackground(pbg);
        pill.setClipToOutline(true);
        boolean full = "full".equals(area());
        LinearLayout main = row();
        main.setPadding(dp(18), 0, dp(8), 0);
        main.setBackground(Ui.pressable(0, Ui.HOVER, 0));
        ImageView mi = new ImageView(this);
        mi.setImageDrawable(new Ui.IconDrawable(full ? "full" : "rect", Ui.TEXT, 0.92f));
        main.addView(mi, new LinearLayout.LayoutParams(dp(22), dp(22)));
        TextView mt = Ui.label(this, full ? "Full screen" : "Free select", 14, Ui.TEXT, false);
        mt.setSingleLine(true);
        mt.setPadding(dp(12), 0, 0, 0);
        main.addView(mt);
        main.setOnClickListener(v -> act(ACT_SNIP));
        main.setContentDescription("Snip");
        pill.addView(main, new LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.MATCH_PARENT, 1f));
        View div = new View(this);
        div.setBackgroundColor(Ui.LINE);
        LinearLayout.LayoutParams dl = new LinearLayout.LayoutParams(Math.max(1, dp(1)), dp(30));
        pill.addView(div, dl);
        View chev = new View(this);
        chev.setBackground(Ui.pressable(0, Ui.HOVER, 0));
        chev.setForeground(new Ui.IconDrawable("chevron", Ui.TEXT, 0.4f));
        chev.setContentDescription("Choose the snipping area");
        chev.setOnClickListener(v -> showAreaMenu(pill));
        pill.addView(chev, new LinearLayout.LayoutParams(dp(46), LinearLayout.LayoutParams.MATCH_PARENT));
        col.addView(pill, new LinearLayout.LayoutParams(dp(214), dp(58)));
        TextView cap = Ui.label(this, "Snipping area", 11.5f, Ui.MUTED, false);
        cap.setGravity(Gravity.CENTER);
        LinearLayout.LayoutParams cl = new LinearLayout.LayoutParams(LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.WRAP_CONTENT);
        cl.topMargin = dp(8);
        col.addView(cap, cl);
        return col;
    }

    void showAreaMenu(View anchor) {
        if (areaMenu != null) { areaMenu.dismiss(); areaMenu = null; return; }
        LinearLayout list = new LinearLayout(this);
        list.setOrientation(LinearLayout.VERTICAL);
        list.setPadding(dp(6), dp(6), dp(6), dp(6));
        android.graphics.drawable.GradientDrawable bg = Ui.round(0xFA242424, dp(12));
        bg.setStroke(Math.max(1, dp(1)), 0x30FFFFFF);
        list.setBackground(bg);
        String[][] items = {{"full", "Full screen", "The whole screen"}, {"rect", "Free select", "Drag the area you want"}};
        for (final String[] it : items) {
            LinearLayout r = row();
            r.setPadding(dp(12), dp(10), dp(16), dp(10));
            boolean sel = it[0].equals(area());
            r.setBackground(sel ? Ui.round(0x22FFFFFF, dp(8)) : Ui.pressable(0, Ui.HOVER, dp(8)));
            ImageView ic = new ImageView(this);
            ic.setImageDrawable(new Ui.IconDrawable(it[0], sel ? Ui.ACCENT : Ui.TEXT, 0.92f));
            r.addView(ic, new LinearLayout.LayoutParams(dp(22), dp(22)));
            LinearLayout tx = new LinearLayout(this);
            tx.setOrientation(LinearLayout.VERTICAL);
            tx.setPadding(dp(12), 0, 0, 0);
            tx.addView(Ui.label(this, it[1], 14, Ui.TEXT, sel));
            tx.addView(Ui.label(this, it[2], 11, Ui.MUTED, false));
            r.addView(tx);
            r.setOnClickListener(v -> {
                Store.setStr(this, "area", it[0]);
                if (areaMenu != null) { areaMenu.dismiss(); areaMenu = null; }
                buildRibbon();
            });
            list.addView(r, new LinearLayout.LayoutParams(dp(214), LinearLayout.LayoutParams.WRAP_CONTENT));
        }
        areaMenu = new android.widget.PopupWindow(list, LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.WRAP_CONTENT, false);
        areaMenu.setOutsideTouchable(true);
        areaMenu.setBackgroundDrawable(new android.graphics.drawable.ColorDrawable(0));
        areaMenu.setElevation(dp(10));
        areaMenu.setOnDismissListener(() -> areaMenu = null);
        try { areaMenu.showAsDropDown(anchor, 0, dp(6)); } catch (Exception e) { areaMenu = null; }
    }

    void openCaptures() {
        try {
            Intent g = new Intent(Intent.ACTION_VIEW, android.provider.MediaStore.Images.Media.EXTERNAL_CONTENT_URI).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK);
            startActivity(g);
        } catch (Exception e) {
            try { startActivity(Intent.makeMainSelectorActivity(Intent.ACTION_MAIN, Intent.CATEGORY_APP_GALLERY).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)); }
            catch (Exception e2) { toast("Your captures are in Pictures › " + Store.FOLDER + " and Movies › " + Store.FOLDER); }
        }
    }

    LinearLayout.LayoutParams lp(int gap) {
        LinearLayout.LayoutParams l = new LinearLayout.LayoutParams(LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.WRAP_CONTENT);
        l.leftMargin = gap; l.rightMargin = gap;
        return l;
    }

    LinearLayout row() { LinearLayout l = new LinearLayout(this); l.setOrientation(LinearLayout.HORIZONTAL); l.setGravity(Gravity.CENTER_VERTICAL); return l; }
    View gap(int w) { View v = new View(this); v.setLayoutParams(new LinearLayout.LayoutParams(dp(w), 1)); return v; }

    View sep() {
        View s = new View(this);
        s.setBackgroundColor(Ui.LINE);
        LinearLayout.LayoutParams l = new LinearLayout.LayoutParams(Math.max(1, dp(1)), dp(58));
        l.leftMargin = dp(12); l.rightMargin = dp(12);
        s.setLayoutParams(l);
        return s;
    }

    void dragWith(View handle) {
        handle.setOnTouchListener(new View.OnTouchListener() {
            float sx, sy; int ox, oy;
            @Override public boolean onTouch(View v, MotionEvent e) {
                if (ribbonLp == null || ribbon == null) return false;
                switch (e.getActionMasked()) {
                    case MotionEvent.ACTION_DOWN: sx = e.getRawX(); sy = e.getRawY(); ox = ribbonLp.x; oy = ribbonLp.y; return true;
                    case MotionEvent.ACTION_MOVE:
                        ribbonLp.x = ox + Math.round(e.getRawX() - sx); ribbonLp.y = oy + Math.round(e.getRawY() - sy);
                        try { wm.updateViewLayout(ribbon, ribbonLp); } catch (Exception ignored) { }
                        return true;
                    case MotionEvent.ACTION_UP: case MotionEvent.ACTION_CANCEL:
                        keepRibbonOnScreen();
                        Store.setNum(CaptureService.this, kx(), ribbonLp.x); Store.setNum(CaptureService.this, ky(), ribbonLp.y);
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

    // ---- the small floating button that opens the ribbon (for when there's no keyboard) ----
    void updateBubble() {
        boolean want = canOverlay() && Store.flag(this, "ribbon", true) && !ribbonShown;
        if (!want) { removeBubble(); return; }
        if (bubble != null) return;
        View b = new View(this);
        android.graphics.drawable.GradientDrawable bg = Ui.round(0xEE222222, dp(24));
        bg.setStroke(Math.max(1, dp(1)), 0x40FFFFFF);
        b.setBackground(bg);
        b.setForeground(new Ui.IconDrawable("logo", Ui.TEXT, 0.5f));
        b.setElevation(dp(8));
        b.setContentDescription("Open the Capture ribbon");
        bubbleLp = overlayParams(dp(48), dp(48));
        screenSize();
        bubbleLp.x = Store.num(this, "bx", capW - dp(64));
        bubbleLp.y = Store.num(this, "by", capH / 3);
        b.setOnTouchListener(new View.OnTouchListener() {
            float sx, sy; int ox, oy; boolean moved;
            @Override public boolean onTouch(View v, MotionEvent e) {
                switch (e.getActionMasked()) {
                    case MotionEvent.ACTION_DOWN: sx = e.getRawX(); sy = e.getRawY(); ox = bubbleLp.x; oy = bubbleLp.y; moved = false; v.setAlpha(0.8f); return true;
                    case MotionEvent.ACTION_MOVE:
                        if (Math.hypot(e.getRawX() - sx, e.getRawY() - sy) > dp(6)) moved = true;
                        if (moved) {
                            bubbleLp.x = ox + Math.round(e.getRawX() - sx); bubbleLp.y = oy + Math.round(e.getRawY() - sy);
                            try { wm.updateViewLayout(v, bubbleLp); } catch (Exception ignored) { }
                        }
                        return true;
                    case MotionEvent.ACTION_UP:
                        v.setAlpha(1f);
                        if (!moved) { showRibbon(); return true; }
                        screenSize();
                        bubbleLp.x = Math.max(0, Math.min(capW - v.getWidth(), bubbleLp.x));
                        bubbleLp.y = Math.max(0, Math.min(capH - v.getHeight(), bubbleLp.y));
                        try { wm.updateViewLayout(v, bubbleLp); } catch (Exception ignored) { }
                        Store.setNum(CaptureService.this, "bx", bubbleLp.x); Store.setNum(CaptureService.this, "by", bubbleLp.y);
                        return true;
                    case MotionEvent.ACTION_CANCEL: v.setAlpha(1f); return true;
                }
                return false;
            }
        });
        try { wm.addView(b, bubbleLp); bubble = b; } catch (Exception ignored) { }
    }

    void removeBubble() {
        if (bubble != null) { try { wm.removeView(bubble); } catch (Exception ignored) { } bubble = null; }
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
