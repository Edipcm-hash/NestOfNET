package com.nestofnet.mobile;

import android.os.SystemClock;
import android.view.View;
import android.widget.TextView;

import androidx.test.espresso.UiController;
import androidx.test.espresso.ViewAction;

import org.hamcrest.Matcher;

import static androidx.test.espresso.matcher.ViewMatchers.isAssignableFrom;

/** Polls the UI until a text/visibility condition is true (the client refreshes on a timer). */
final class Wait {

    private Wait() {
    }

    static ViewAction forText(final String expected) {
        return new ViewAction() {
            @Override
            public Matcher<View> getConstraints() {
                return isAssignableFrom(TextView.class);
            }

            @Override
            public String getDescription() {
                return "wait for text " + expected;
            }

            @Override
            public void perform(UiController uiController, View view) {
                long deadline = SystemClock.uptimeMillis() + 15000;
                while (SystemClock.uptimeMillis() < deadline) {
                    CharSequence value = ((TextView) view).getText();
                    if (value != null && expected.contentEquals(value)) return;
                    uiController.loopMainThreadForAtLeast(100);
                }
                CharSequence value = ((TextView) view).getText();
                throw new AssertionError("text '" + expected + "' not shown; was '" + value + "'");
            }
        };
    }

    static ViewAction forVisibility(final int visibility) {
        return new ViewAction() {
            @Override
            public Matcher<View> getConstraints() {
                return isAssignableFrom(View.class);
            }

            @Override
            public String getDescription() {
                return "wait for visibility " + visibility;
            }

            @Override
            public void perform(UiController uiController, View view) {
                long deadline = SystemClock.uptimeMillis() + 15000;
                while (SystemClock.uptimeMillis() < deadline) {
                    if (view.getVisibility() == visibility) return;
                    uiController.loopMainThreadForAtLeast(100);
                }
                throw new AssertionError("view did not reach visibility " + visibility);
            }
        };
    }
}
