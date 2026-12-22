package com.dtron.snippet;

import android.graphics.Bitmap;
import android.graphics.Rect;

import com.google.android.gms.tasks.OnFailureListener;
import com.google.android.gms.tasks.OnSuccessListener;
import com.google.mlkit.vision.common.InputImage;
import com.google.mlkit.vision.text.Text;
import com.google.mlkit.vision.text.TextRecognition;
import com.google.mlkit.vision.text.TextRecognizer;
import com.google.mlkit.vision.text.latin.TextRecognizerOptions;

/** Text extractor: Google's on-device text recognition (ML Kit). Small snips are enlarged first — it reads them better. */
final class Ocr {
    interface Done { void text(String text, int lines); void failed(String why); }

    private static TextRecognizer rec;

    static void read(Bitmap src, final Done done) {
        final Bitmap b;
        int big = Math.max(src.getWidth(), src.getHeight());
        float k = big < 500 ? 3f : big < 1100 ? 2f : 1f;
        b = k > 1 ? Bitmap.createScaledBitmap(src, Math.round(src.getWidth() * k), Math.round(src.getHeight() * k), true) : src;
        if (rec == null) rec = TextRecognition.getClient(TextRecognizerOptions.DEFAULT_OPTIONS);
        rec.process(InputImage.fromBitmap(b, 0))
                .addOnSuccessListener(new OnSuccessListener<Text>() {
                    @Override public void onSuccess(Text t) {
                        StringBuilder sb = new StringBuilder();
                        int lines = 0;
                        for (Text.TextBlock blk : t.getTextBlocks()) {
                            for (Text.Line ln : blk.getLines()) {
                                if (sb.length() > 0) sb.append('\n');
                                sb.append(ln.getText());
                                lines++;
                            }
                        }
                        if (b != src) b.recycle();
                        done.text(sb.toString(), lines);
                    }
                })
                .addOnFailureListener(new OnFailureListener() {
                    @Override public void onFailure(Exception e) {
                        if (b != src) b.recycle();
                        done.failed(e.getMessage() == null ? "Text recognition failed" : e.getMessage());
                    }
                });
    }

    /** The part of a picture inside r (clamped to the picture). */
    static Bitmap crop(Bitmap b, Rect r) {
        Rect c = new Rect(r);
        if (!c.intersect(0, 0, b.getWidth(), b.getHeight()) || c.width() < 4 || c.height() < 4) return null;
        return Bitmap.createBitmap(b, c.left, c.top, c.width(), c.height());
    }
}
