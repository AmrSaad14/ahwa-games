// Meta (Facebook) app events: what Facebook needs to measure and improve ads that bring new players (installs,
// first opens and Google Play purchases are logged by the SDK itself), plus the game's own milestones sent from
// C# (Scripts/FacebookEvents.cs). The SDK starts by itself from the manifest entries Editor/PushGradle.cs adds when
// the build has a Facebook client token; without them nothing here does anything.
//
// The advertising ID goes to Meta (com.facebook.sdk.AdvertiserIDCollectionEnabled = true; the game is 16+ and its
// Play advertising ID declaration says "for advertising"): without it Meta can't tell which installs its ads brought.
package com.ahwa.extras;

import android.app.Activity;
import android.os.Bundle;

import com.facebook.FacebookSdk;
import com.facebook.appevents.AppEventsConstants;
import com.facebook.appevents.AppEventsLogger;

public class BBFacebook {
    static AppEventsLogger logger;

    static AppEventsLogger logger(Activity activity) {
        if (!FacebookSdk.isInitialized()) return null;
        if (logger == null) logger = AppEventsLogger.newLogger(activity.getApplicationContext());
        return logger;
    }

    /** The build has Facebook on (an app id and client token in the manifest, and the SDK started). */
    public static boolean on() {
        try { return FacebookSdk.isInitialized(); } catch (Throwable e) { return false; }
    }

    /**
     * One event. kind: tutorial, registration, level, achievement, subscribe, spend.
     * text: the method / level / description / content id; value: the amount (spend), else 0.
     */
    public static void log(Activity activity, String kind, String text, double value) {
        try {
            AppEventsLogger l = logger(activity);
            if (l == null) return;
            Bundle p = new Bundle();
            switch (kind) {
                case "tutorial":
                    p.putString(AppEventsConstants.EVENT_PARAM_SUCCESS, AppEventsConstants.EVENT_PARAM_VALUE_YES);
                    l.logEvent(AppEventsConstants.EVENT_NAME_COMPLETED_TUTORIAL, p);
                    break;
                case "registration":
                    p.putString(AppEventsConstants.EVENT_PARAM_REGISTRATION_METHOD, text);
                    l.logEvent(AppEventsConstants.EVENT_NAME_COMPLETED_REGISTRATION, p);
                    break;
                case "level":
                    p.putString(AppEventsConstants.EVENT_PARAM_LEVEL, text);
                    l.logEvent(AppEventsConstants.EVENT_NAME_ACHIEVED_LEVEL, p);
                    break;
                case "achievement":
                    p.putString(AppEventsConstants.EVENT_PARAM_DESCRIPTION, text);
                    l.logEvent(AppEventsConstants.EVENT_NAME_UNLOCKED_ACHIEVEMENT, p);
                    break;
                case "subscribe":
                    p.putString(AppEventsConstants.EVENT_PARAM_CONTENT_ID, text);
                    l.logEvent(AppEventsConstants.EVENT_NAME_SUBSCRIBE, p);
                    break;
                case "spend":
                    // coins only (they are never sold): the currency is the game's own
                    p.putString(AppEventsConstants.EVENT_PARAM_CONTENT_TYPE, "skin");
                    p.putString(AppEventsConstants.EVENT_PARAM_CONTENT_ID, text);
                    p.putString(AppEventsConstants.EVENT_PARAM_CURRENCY, "COINS");
                    l.logEvent(AppEventsConstants.EVENT_NAME_SPENT_CREDITS, value, p);
                    break;
            }
        } catch (Throwable ignored) { }
    }
}
