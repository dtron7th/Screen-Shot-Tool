package com.dtron.snippet;

import android.app.Activity;
import android.content.Intent;
import android.media.projection.MediaProjectionManager;
import android.os.Build;
import android.os.Bundle;

/**
 * Invisible step that shows Android's "start recording or casting?" prompt. When allowed, the capture service keeps the
 * permission for the rest of its session, so later screenshots don't ask again.
 */
public final class ProjectionActivity extends Activity {
    static final String EXTRA_THEN = "then";   // what to do once allowed: shot, record, color, text
    private static final int REQ = 7;

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        MediaProjectionManager m = (MediaProjectionManager) getSystemService(MEDIA_PROJECTION_SERVICE);
        // Android 14+: share the entire screen only. A "single app" share turns black as soon as you switch programs.
        Intent ask = Build.VERSION.SDK_INT >= 34
                ? m.createScreenCaptureIntent(android.media.projection.MediaProjectionConfig.createConfigForDefaultDisplay())
                : m.createScreenCaptureIntent();
        startActivityForResult(ask, REQ);
    }

    @Override protected void onActivityResult(int req, int res, Intent data) {
        super.onActivityResult(req, res, data);
        if (req == REQ && res == RESULT_OK && data != null) {
            Intent s = new Intent(this, CaptureService.class);
            s.setAction(CaptureService.ACT_PROJECTION);
            s.putExtra("code", res);
            s.putExtra("data", data);
            s.putExtra(EXTRA_THEN, getIntent().getStringExtra(EXTRA_THEN));
            startForegroundService(s);
        }
        finish();
        overridePendingTransition(0, 0);
    }
}
