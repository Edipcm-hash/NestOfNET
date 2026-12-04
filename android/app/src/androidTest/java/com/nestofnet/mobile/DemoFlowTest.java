package com.nestofnet.mobile;

import static androidx.test.espresso.Espresso.onView;
import static androidx.test.espresso.action.ViewActions.click;
import static androidx.test.espresso.action.ViewActions.scrollTo;
import static androidx.test.espresso.assertion.ViewAssertions.matches;
import static androidx.test.espresso.matcher.ViewMatchers.isChecked;
import static androidx.test.espresso.matcher.ViewMatchers.isDisplayed;
import static androidx.test.espresso.matcher.ViewMatchers.withId;
import static androidx.test.espresso.matcher.ViewMatchers.withText;

import android.content.Context;
import android.content.Intent;

import androidx.test.core.app.ActivityScenario;
import androidx.test.core.app.ApplicationProvider;
import androidx.test.ext.junit.runners.AndroidJUnit4;

import com.nestofnet.mobile.data.Prefs;
import com.nestofnet.mobile.ui.StatusOrbView;

import org.junit.Before;
import org.junit.Test;
import org.junit.runner.RunWith;

/** Demo-mode UI flow: every page, toggles, language and activity recreation. */
@RunWith(AndroidJUnit4.class)
public class DemoFlowTest {

    private Context context;

    @Before
    public void setUp() {
        StatusOrbView.animate = false;
        context = ApplicationProvider.getApplicationContext();
        context.getSharedPreferences(Prefs.FILE, Context.MODE_PRIVATE).edit().clear().commit();
        new Prefs(context).setLanguage("en");
    }

    private Intent demo(String page) {
        Intent intent = new Intent(context, MainActivity.class);
        intent.putExtra(MainActivity.EXTRA_DEMO, true);
        intent.putExtra(MainActivity.EXTRA_PAGE, page);
        return intent;
    }

    @Test
    public void dashboardShowsDemoTunnel() {
        try (ActivityScenario<MainActivity> ignored = ActivityScenario.launch(demo("dashboard"))) {
            onView(withId(R.id.heroState)).check(matches(withText("CONNECTED")));
            onView(withId(R.id.latencyValue)).check(matches(withText("84 ms")));
            onView(withId(R.id.ipValue)).check(matches(withText("104.28.249.207")));
            onView(withId(R.id.graph)).check(matches(isDisplayed()));
            onView(withId(R.id.btnPrimary)).check(matches(withText("Disconnect")));
            onView(withId(R.id.statusPill)).check(matches(withText("CONNECTED")));
        }
    }

    @Test
    public void everyPageOpens() {
        try (ActivityScenario<MainActivity> ignored = ActivityScenario.launch(demo("dashboard"))) {
            onView(withId(R.id.nav_scope)).perform(click());
            onView(withId(R.id.modeGroup)).check(matches(isDisplayed()));
            onView(withText("Discord")).check(matches(isDisplayed()));

            onView(withId(R.id.nav_profiles)).perform(click());
            onView(withText("Varsayılan")).check(matches(isDisplayed()));

            onView(withId(R.id.nav_logs)).perform(click());
            onView(withId(R.id.logText)).check(matches(isDisplayed()));

            onView(withId(R.id.nav_settings)).perform(click());
            onView(withId(R.id.editHost)).check(matches(isDisplayed()));
            onView(withId(R.id.switchDemo)).check(matches(isChecked()));
        }
    }

    @Test
    public void scopeToggleAndRotationKeepPage() {
        try (ActivityScenario<MainActivity> scenario = ActivityScenario.launch(demo("scope"))) {
            onView(withText("Discord")).perform(Wait.forVisibility(android.view.View.VISIBLE));
            onView(withId(R.id.switchAllApps)).perform(click());
            onView(withId(R.id.switchAllApps)).check(matches(isChecked()));
            scenario.recreate();
            onView(withText("Discord")).perform(Wait.forVisibility(android.view.View.VISIBLE));
            onView(withId(R.id.modeGroup)).check(matches(isDisplayed()));
        }
    }

    @Test
    public void turkishLocaleChangesLabels() {
        new Prefs(context).setLanguage("tr");
        try (ActivityScenario<MainActivity> ignored = ActivityScenario.launch(demo("dashboard"))) {
            onView(withId(R.id.heroState)).check(matches(withText("BAĞLI")));
            onView(withId(R.id.navLabelDashboard)).check(matches(withText("Genel Bakış")));
        }
    }

    @Test
    public void settingsSwitchDemoTurnsDemoOff() {
        try (ActivityScenario<MainActivity> ignored = ActivityScenario.launch(demo("settings"))) {
            onView(withId(R.id.switchDemo)).perform(scrollTo(), click());
            onView(withId(R.id.bannerCard)).perform(Wait.forVisibility(android.view.View.VISIBLE));
            onView(withId(R.id.bannerTitle)).check(matches(withText("No PC connection yet")));
        }
    }
}
