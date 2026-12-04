package com.nestofnet.mobile;

import static androidx.test.espresso.Espresso.onView;
import static androidx.test.espresso.action.ViewActions.click;
import static androidx.test.espresso.assertion.ViewAssertions.matches;
import static androidx.test.espresso.matcher.ViewMatchers.isDisplayed;
import static androidx.test.espresso.matcher.ViewMatchers.withId;
import static androidx.test.espresso.matcher.ViewMatchers.withText;

import android.content.Context;
import android.content.Intent;
import android.view.View;

import androidx.test.core.app.ActivityScenario;
import androidx.test.core.app.ApplicationProvider;
import androidx.test.ext.junit.runners.AndroidJUnit4;

import com.nestofnet.mobile.data.Prefs;
import com.nestofnet.mobile.ui.StatusOrbView;

import org.junit.After;
import org.junit.Before;
import org.junit.Test;
import org.junit.runner.RunWith;

/** Real HTTP path against an on-device mock of the Windows control API. */
@RunWith(AndroidJUnit4.class)
public class MockEngineTest {

    private Context context;
    private MockEngine engine;

    @Before
    public void setUp() throws Exception {
        StatusOrbView.animate = false;
        context = ApplicationProvider.getApplicationContext();
        context.getSharedPreferences(Prefs.FILE, Context.MODE_PRIVATE).edit().clear().commit();
        Prefs prefs = new Prefs(context);
        prefs.setLanguage("en");
        engine = new MockEngine();
        prefs.saveConnection("127.0.0.1", engine.port, "test-token");
        prefs.setIntervalSeconds(1);
    }

    @After
    public void tearDown() {
        if (engine != null) engine.close();
        context.getSharedPreferences(Prefs.FILE, Context.MODE_PRIVATE).edit().clear().commit();
    }

    private Intent intent() {
        Intent intent = new Intent(context, MainActivity.class);
        intent.putExtra(MainActivity.EXTRA_PAGE, "dashboard");
        return intent;
    }

    @Test
    public void statusParsesAndDisconnectSendsCommand() {
        try (ActivityScenario<MainActivity> ignored = ActivityScenario.launch(intent())) {
            onView(withId(R.id.heroState)).perform(Wait.forText("CONNECTED"));
            onView(withId(R.id.ipValue)).check(matches(withText("104.28.249.207")));
            onView(withId(R.id.latencyValue)).check(matches(withText("84 ms")));
            onView(withId(R.id.detailEndpoint)).check(matches(withText("162.159.192.2:2408")));

            onView(withId(R.id.btnPrimary)).perform(click());
            onView(withId(R.id.heroState)).perform(Wait.forText("OFF"));
            org.junit.Assert.assertEquals("disconnect", engine.lastAction);

            onView(withId(R.id.btnPrimary)).perform(click());
            onView(withId(R.id.heroState)).perform(Wait.forText("CONNECTED"));
            org.junit.Assert.assertEquals("connect", engine.lastAction);
        }
    }

    @Test
    public void scopeToggleSendsWholeScope() {
        try (ActivityScenario<MainActivity> ignored = ActivityScenario.launch(intent())) {
            onView(withId(R.id.heroState)).perform(Wait.forText("CONNECTED"));
            onView(withId(R.id.nav_scope)).perform(click());
            onView(withText("Discord")).perform(Wait.forVisibility(View.VISIBLE));
            onView(withId(R.id.switchAllApps)).perform(click());
            waitForAction("set-scope");
        }
    }

    private void waitForAction(String action) {
        long deadline = System.currentTimeMillis() + 15000;
        while (System.currentTimeMillis() < deadline) {
            if (action.equals(engine.lastAction)) return;
            try {
                Thread.sleep(100);
            } catch (InterruptedException ex) {
                Thread.currentThread().interrupt();
                break;
            }
        }
        org.junit.Assert.assertEquals(action, engine.lastAction);
    }

    @Test
    public void unauthorizedTokenShowsBanner() throws Exception {
        if (engine != null) engine.close();
        engine = new MockEngine();
        engine.token = "server-secret";
        Prefs prefs = new Prefs(context);
        prefs.saveConnection("127.0.0.1", engine.port, "wrong-token");
        prefs.setIntervalSeconds(1);

        try (ActivityScenario<MainActivity> ignored = ActivityScenario.launch(intent())) {
            onView(withId(R.id.bannerCard)).perform(Wait.forVisibility(View.VISIBLE));
            onView(withId(R.id.bannerTitle)).check(matches(withText("PC unreachable")));
            onView(withId(R.id.bannerDesc)).check(matches(isDisplayed()));
        }
    }
}
