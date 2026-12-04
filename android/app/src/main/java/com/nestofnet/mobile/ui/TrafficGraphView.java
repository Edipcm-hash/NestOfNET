package com.nestofnet.mobile.ui;

import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.LinearGradient;
import android.graphics.Paint;
import android.graphics.Path;
import android.graphics.Shader;
import android.util.AttributeSet;
import android.view.View;

import com.nestofnet.mobile.util.Fmt;

import java.util.ArrayList;
import java.util.List;

/** Two-series smooth traffic graph (download mint, upload iris) with grid and labels. */
public final class TrafficGraphView extends View {

    private final Paint line = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint fill = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint grid = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint text = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Path path = new Path();
    private final Path area = new Path();

    private final List<Long> down = new ArrayList<Long>();
    private final List<Long> up = new ArrayList<Long>();
    private float density = 1f;

    public TrafficGraphView(Context context) {
        super(context);
        init();
    }

    public TrafficGraphView(Context context, AttributeSet attrs) {
        super(context, attrs);
        init();
    }

    public TrafficGraphView(Context context, AttributeSet attrs, int defStyleAttr) {
        super(context, attrs, defStyleAttr);
        init();
    }

    private void init() {
        density = getResources().getDisplayMetrics().density;
        line.setStyle(Paint.Style.STROKE);
        line.setStrokeWidth(1.8f * density);
        line.setStrokeCap(Paint.Cap.ROUND);
        line.setStrokeJoin(Paint.Join.ROUND);
        fill.setStyle(Paint.Style.FILL);
        grid.setStyle(Paint.Style.STROKE);
        grid.setStrokeWidth(1 * density);
        grid.setColor(Color.argb(20, 225, 235, 255));
        text.setColor(Color.argb(150, 126, 146, 176));
        text.setTextSize(9 * density);
        text.setAntiAlias(true);
    }

    public void setData(List<Long> download, List<Long> upload) {
        down.clear();
        up.clear();
        if (download != null) down.addAll(download);
        if (upload != null) up.addAll(upload);
        while (down.size() > 60) down.remove(0);
        while (up.size() > 60) up.remove(0);
        invalidate();
    }

    public void clear() {
        down.clear();
        up.clear();
        invalidate();
    }

    @Override
    protected void onDraw(Canvas canvas) {
        float width = getWidth();
        float height = getHeight();
        if (width < 40 || height < 40) return;

        float left = 4 * density;
        float right = width - 50 * density;
        float top = 8 * density;
        float bottom = height - 18 * density;
        if (right <= left || bottom <= top) return;

        long max = 1;
        for (Long value : down) max = Math.max(max, value == null ? 0 : value);
        for (Long value : up) max = Math.max(max, value == null ? 0 : value);
        max = niceMax(max);

        for (int i = 0; i <= 3; i++) {
            float y = bottom - (bottom - top) * i / 3f;
            canvas.drawLine(left, y, right, y, grid);
            String label = i == 0 ? "0" : Fmt.rate(Math.round(max * i / 3.0));
            canvas.drawText(label, right + 5 * density, y + 3 * density, text);
        }

        float plotWidth = right - left;
        float plotHeight = bottom - top;
        drawSeries(canvas, down, Color.rgb(77, 225, 193), left, right, top, bottom, max, true);
        drawSeries(canvas, up, Color.rgb(124, 140, 255), left, right, top, bottom, max, false);

        canvas.drawText("-60s", left, height - 4 * density, text);
        canvas.drawText("-30s", left + plotWidth / 2f - 10 * density, height - 4 * density, text);
        canvas.drawText(getResources().getString(com.nestofnet.mobile.R.string.now),
                right - 16 * density, height - 4 * density, text);
        if (down.isEmpty() && up.isEmpty()) {
            canvas.drawLine(left, bottom, right, bottom, grid);
        }
    }

    private void drawSeries(Canvas canvas, List<Long> values, int color,
                            float left, float right, float top, float bottom, long max, boolean fillArea) {
        if (values.size() < 2) return;
        float plotWidth = right - left;
        float plotHeight = bottom - top;
        int count = values.size();
        float step = plotWidth / Math.max(1, count - 1);
        path.reset();
        float firstX = left;
        float firstY = bottom - plotHeight * clamp(values.get(0)) / max;
        path.moveTo(firstX, firstY);
        for (int i = 1; i < count; i++) {
            float x = left + step * i;
            float y = bottom - plotHeight * clamp(values.get(i)) / max;
            float previousX = left + step * (i - 1);
            float previousY = bottom - plotHeight * clamp(values.get(i - 1)) / max;
            float mid = (previousX + x) / 2f;
            path.cubicTo(mid, previousY, mid, y, x, y);
        }
        if (fillArea) {
            area.reset();
            area.moveTo(firstX, bottom);
            area.lineTo(firstX, firstY);
            for (int i = 1; i < count; i++) {
                float x = left + step * i;
                float y = bottom - plotHeight * clamp(values.get(i)) / max;
                float previousX = left + step * (i - 1);
                float previousY = bottom - plotHeight * clamp(values.get(i - 1)) / max;
                float mid = (previousX + x) / 2f;
                area.cubicTo(mid, previousY, mid, y, x, y);
            }
            area.lineTo(left + step * (count - 1), bottom);
            area.close();
            fill.setShader(new LinearGradient(0, top, 0, bottom,
                    new int[] { Color.argb(70, Color.red(color), Color.green(color), Color.blue(color)),
                            Color.argb(0, Color.red(color), Color.green(color), Color.blue(color)) },
                    null, Shader.TileMode.CLAMP));
            canvas.drawPath(area, fill);
            fill.setShader(null);
        }
        line.setColor(color);
        canvas.drawPath(path, line);
    }

    private static long clamp(long value) {
        return Math.max(0, value);
    }

    private static long niceMax(long value) {
        long[] steps = new long[] { 64 * 1024, 256 * 1024, 512 * 1024, 1024 * 1024,
                2 * 1024 * 1024, 5 * 1024 * 1024, 10 * 1024 * 1024, 20 * 1024 * 1024,
                50 * 1024 * 1024, 100 * 1024 * 1024 };
        for (long step : steps) {
            if (value <= step) return step;
        }
        return (value / (100L * 1024 * 1024) + 1) * 100L * 1024 * 1024;
    }
}
