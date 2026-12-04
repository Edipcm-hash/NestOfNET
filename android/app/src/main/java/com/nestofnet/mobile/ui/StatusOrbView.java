package com.nestofnet.mobile.ui;

import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.graphics.Path;
import android.graphics.RadialGradient;
import android.graphics.RectF;
import android.graphics.Shader;
import android.os.Handler;
import android.os.Looper;
import android.util.AttributeSet;
import android.view.View;

/** Animated status ring: colour follows the tunnel state, arcs rotate while attached. */
public final class StatusOrbView extends View {

    /** Tests turn this off so the app can reach an idle main looper. */
    public static boolean animate = true;

    private static final int GRID = Color.argb(26, 255, 255, 255);
    private static final int BASE = Color.argb(34, 255, 255, 255);

    private final Paint paint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final RectF rect = new RectF();
    private final Path hex = new Path();
    private final Handler handler = new Handler(Looper.getMainLooper());
    private final Runnable ticker = new Runnable() {
        @Override
        public void run() {
            angle = (angle + (busy ? 4.5f : 0.8f)) % 360f;
            invalidate();
            if (animate && isAttachedToWindow()) handler.postDelayed(this, 50);
        }
    };

    private String state = "not_installed";
    private boolean busy;
    private float angle;
    private int color = Color.rgb(110, 128, 155);
    private float density = 1f;

    public StatusOrbView(Context context) {
        super(context);
        init();
    }

    public StatusOrbView(Context context, AttributeSet attrs) {
        super(context, attrs);
        init();
    }

    public StatusOrbView(Context context, AttributeSet attrs, int defStyleAttr) {
        super(context, attrs, defStyleAttr);
        init();
    }

    private void init() {
        density = getResources().getDisplayMetrics().density;
        setLayerType(LAYER_TYPE_SOFTWARE, null);
    }

    public void setState(String state) {
        String next = state == null ? "not_installed" : state;
        int nextColor;
        if ("connected".equals(next)) nextColor = Color.rgb(77, 225, 193);
        else if ("degraded".equals(next)) nextColor = Color.rgb(255, 184, 107);
        else if ("connecting".equals(next)) nextColor = Color.rgb(124, 140, 255);
        else if ("disabled".equals(next)) nextColor = Color.rgb(74, 90, 117);
        else nextColor = Color.rgb(110, 128, 155);
        if (next.equals(state) && nextColor == color) return;
        state = next;
        color = nextColor;
        invalidate();
    }

    public void setBusy(boolean busy) {
        if (this.busy == busy) return;
        this.busy = busy;
        invalidate();
    }

    @Override
    protected void onMeasure(int widthMeasureSpec, int heightMeasureSpec) {
        int fallback = (int) (104 * density);
        int width = resolveSize(fallback, widthMeasureSpec);
        int height = resolveSize(fallback, heightMeasureSpec);
        setMeasuredDimension(width, height);
    }

    @Override
    protected void onAttachedToWindow() {
        super.onAttachedToWindow();
        if (animate) handler.postDelayed(ticker, 50);
    }

    /** Stops the paint loop while the activity is in the background. */
    public void stopAnimation() {
        handler.removeCallbacks(ticker);
    }

    public void startAnimation() {
        if (!animate || !isAttachedToWindow()) return;
        handler.removeCallbacks(ticker);
        handler.postDelayed(ticker, 50);
    }

    @Override
    protected void onDetachedFromWindow() {
        handler.removeCallbacks(ticker);
        super.onDetachedFromWindow();
    }

    @Override
    protected void onDraw(Canvas canvas) {
        float width = getWidth();
        float height = getHeight();
        if (width < 20 || height < 20) return;
        float cx = width / 2f;
        float cy = height / 2f;
        float radius = Math.min(width, height) / 2f - 7 * density;

        paint.setStyle(Paint.Style.FILL);
        paint.setShader(new RadialGradient(cx, cy, radius + 12 * density,
                new int[] { withAlpha(color, 84), withAlpha(color, 24), Color.TRANSPARENT },
                new float[] { 0f, 0.62f, 1f }, Shader.TileMode.CLAMP));
        canvas.drawCircle(cx, cy, radius + 12 * density, paint);
        paint.setShader(null);

        paint.setStyle(Paint.Style.STROKE);
        paint.setStrokeWidth(1 * density);
        paint.setColor(BASE);
        canvas.drawCircle(cx, cy, radius, paint);

        float arcRadius = radius - 9 * density;
        rect.set(cx - arcRadius, cy - arcRadius, cx + arcRadius, cy + arcRadius);
        int[] colors = new int[] { color, Color.rgb(124, 140, 255), Color.rgb(197, 107, 255) };
        for (int i = 0; i < 3; i++) {
            paint.setColor(withAlpha(colors[i], "not_installed".equals(state) ? 70 : 220));
            paint.setStrokeWidth((busy ? 3f : 2.4f) * density);
            paint.setStrokeCap(Paint.Cap.ROUND);
            float start = angle + i * 120f;
            canvas.drawArc(rect, start, 62f, false, paint);
        }

        paint.setStyle(Paint.Style.STROKE);
        paint.setStrokeWidth(1.4f * density);
        paint.setColor(withAlpha(color, 190));
        float hexRadius = radius * 0.46f;
        hex.reset();
        for (int i = 0; i < 6; i++) {
            double a = Math.toRadians(60 * i - 30);
            float x = cx + (float) (Math.cos(a) * hexRadius);
            float y = cy + (float) (Math.sin(a) * hexRadius);
            if (i == 0) hex.moveTo(x, y);
            else hex.lineTo(x, y);
        }
        hex.close();
        canvas.drawPath(hex, paint);

        paint.setStyle(Paint.Style.FILL);
        paint.setColor(color);
        canvas.drawCircle(cx, cy, 6.5f * density, paint);

        paint.setStyle(Paint.Style.STROKE);
        paint.setStrokeWidth(1 * density);
        paint.setColor(GRID);
        canvas.drawCircle(cx, cy, radius + 4 * density, paint);
    }

    private static int withAlpha(int color, int alpha) {
        return Color.argb(alpha, Color.red(color), Color.green(color), Color.blue(color));
    }
}
