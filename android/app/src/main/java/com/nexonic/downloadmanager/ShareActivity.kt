package com.nexonic.downloadmanager

import android.content.Intent
import android.net.Uri
import android.os.Bundle
import android.widget.Toast
import androidx.activity.ComponentActivity
import androidx.activity.compose.setContent
import androidx.core.content.IntentCompat
import com.nexonic.downloadmanager.browser.Offer
import com.nexonic.downloadmanager.core.AppLanguage
import com.nexonic.downloadmanager.core.Links
import com.nexonic.downloadmanager.core.Playlists
import com.nexonic.downloadmanager.core.tr
import com.nexonic.downloadmanager.data.Downloads
import com.nexonic.downloadmanager.torrent.TorrentPreview
import com.nexonic.downloadmanager.ui.AddDownloadSheet
import com.nexonic.downloadmanager.ui.NexonicTheme

/**
 * Links shared from other apps (Share → Download with Nexonic): the download window opens as a pop-up over the app you
 * shared from, and you stay there once the download is added. Torrents, playlists and profiles, and everyone who turned
 * the pop-up off in Settings, get the full app instead. Browsers that let you pick an external download manager hand
 * their downloads over here too.
 */
class ShareActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        AppLanguage.load(this)
        Downloads.init(this)
        // A browser handing a download to an external download manager (Vivaldi, Quetta and others): a typed web link.
        val handoff = handoffOffer(intent)
        if (handoff != null) {
            val forward = !Downloads.settings.sharePopup || TorrentPreview.isTorrent(handoff.url) ||
                intent.type.equals("application/x-bittorrent", true) || Playlists.isPlaylist(handoff.url)
            if (forward) {
                startActivity(Intent(intent).setClass(this, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
                finish()
                return
            }
            setContent {
                NexonicTheme {
                    AddDownloadSheet(given = handoff, text = null) { message ->
                        if (message != null) Toast.makeText(this, tr(message), Toast.LENGTH_SHORT).show()
                        finish()
                    }
                }
            }
            return
        }
        val text = listOfNotNull(intent.getStringExtra(Intent.EXTRA_TEXT), intent.getStringExtra(Intent.EXTRA_SUBJECT)).joinToString(" ")
        val links = Links.split(text)
        val single = links.singleOrNull()
        val isTorrent = text.contains("magnet:?", ignoreCase = true) ||
            intent.type.equals("application/x-bittorrent", true) ||
            (single != null && TorrentPreview.isTorrent(single))
        val fullApp = !Downloads.settings.sharePopup || links.isEmpty() || isTorrent ||
            (single != null && Playlists.isPlaylist(single))
        if (fullApp) {
            startActivity(Intent(intent).setClass(this, MainActivity::class.java).addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
            finish()
            return
        }
        setContent {
            NexonicTheme {
                AddDownloadSheet(given = null, text = links.joinToString("\n")) { message ->
                    if (message != null) Toast.makeText(this, tr(message), Toast.LENGTH_SHORT).show()
                    finish()
                }
            }
        }
    }

    companion object {
        /**
         * The download a browser passes on with ACTION_VIEW: the link plus the file type, and when the browser sends
         * them, the page it came from and its request headers (cookies and user agent), so signed-in downloads work.
         */
        fun handoffOffer(intent: Intent?): Offer? {
            if (intent == null || intent.action != Intent.ACTION_VIEW || intent.type.isNullOrBlank()) return null
            val url = intent.dataString?.takeIf { Links.isWebLink(it) } ?: return null
            val headers = intent.getBundleExtra("com.android.browser.headers")
            fun header(name: String): String? = headers?.let { h ->
                h.keySet().firstOrNull { it.equals(name, true) }?.let { h.getString(it) }
            }?.takeIf { it.isNotBlank() }
            val referrer = header("Referer")
                ?: IntentCompat.getParcelableExtra(intent, Intent.EXTRA_REFERRER, Uri::class.java)?.toString()
                    ?.takeIf { Links.isWebLink(it) }
            val name = intent.getStringExtra(Intent.EXTRA_TITLE)?.takeIf { it.isNotBlank() && !it.contains('/') }
            val mime = intent.type?.takeIf { it != "*/*" }
            return Offer(url = url, fileName = name, mime = mime, referer = referrer,
                userAgent = header("User-Agent"), cookies = header("Cookie"))
        }
    }

    override fun finish() {
        super.finish()
        @Suppress("DEPRECATION") overridePendingTransition(0, 0)
    }
}
