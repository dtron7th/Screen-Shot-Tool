package com.dtron.snippet;

import android.app.Activity;
import android.content.Intent;
import android.net.Uri;
import android.os.Bundle;
import android.widget.Toast;

import java.io.File;
import java.io.FileInputStream;

/** After Stop: Android's save picker chooses where the video goes. Cancel keeps it in Movies › Sozin Snippets. */
public final class SaveVideoActivity extends Activity {
    static final int REQ = 9;
    File file;
    String name;

    @Override protected void onCreate(Bundle b) {
        super.onCreate(b);
        String path = getIntent().getStringExtra("file");
        file = path == null ? null : new File(path);
        if (file == null || !file.exists()) { finish(); return; }
        name = "Recording " + Store.stamp();
        Intent i = new Intent(Intent.ACTION_CREATE_DOCUMENT);
        i.addCategory(Intent.CATEGORY_OPENABLE);
        i.setType("video/mp4");
        i.putExtra(Intent.EXTRA_TITLE, name + ".mp4");
        try { startActivityForResult(i, REQ); }
        catch (Exception e) { keepInGallery(); }
    }

    @Override protected void onActivityResult(int req, int res, Intent data) {
        super.onActivityResult(req, res, data);
        if (res == RESULT_OK && data != null && data.getData() != null) {
            Uri u = data.getData();
            try {
                Store.copy(new FileInputStream(file), getContentResolver().openOutputStream(u));
                file.delete();
                done(u, "Recording saved");
                return;
            } catch (Exception e) {
                Toast.makeText(this, "Couldn't save there — kept in Movies › " + Store.FOLDER, Toast.LENGTH_LONG).show();
            }
        }
        keepInGallery();
    }

    void keepInGallery() {
        Uri u = Store.saveVideo(this, file, name);
        if (u != null) { file.delete(); done(u, "Recording saved to Movies › " + Store.FOLDER); }
        else { Toast.makeText(this, "The recording could not be saved", Toast.LENGTH_LONG).show(); finish(); }
    }

    void done(Uri u, String msg) {
        Toast.makeText(this, msg, Toast.LENGTH_LONG).show();
        try {
            Intent v = new Intent(Intent.ACTION_VIEW).setDataAndType(u, "video/mp4").addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
            startActivity(Intent.createChooser(v, "Play the recording"));
        } catch (Exception ignored) { }
        finish();
    }
}
