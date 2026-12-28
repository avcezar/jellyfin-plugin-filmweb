/* Filmweb ratings – Jellyfin web client additions.
 * Loaded from index.html (via the File Transformation plugin):
 *  - detail page of a movie or series: a Filmweb badge (logo, users' and critics' rating) linking to the Filmweb page,
 *    and the Filmweb logo instead of the star / tomato icon when those values come from Filmweb (also a link),
 *  - episode page and video player: the episode's own Filmweb rating, or its series' when Filmweb has none,
 *  - home screen: captions under the cards of the Filmweb sections.
 */
(function () {
    'use strict';
    if (window.__filmwebRatingsLoaded) { return; }
    window.__filmwebRatingsLoaded = true;

    var BASE = (function () {
        var p = window.location.pathname;
        var i = p.toLowerCase().indexOf('/web/');
        return i >= 0 ? p.substring(0, i) : (p.toLowerCase().endsWith('/web') ? p.slice(0, -4) : '');
    })();
    var API = 'FilmwebRatings';
    var STYLE_ID = 'fwr-style';
    var settings = null;
    var sourcesByKey = {};
    var currentItemId = null;
    var lastData = {};
    var renderTimer = null;
    var osdTimer = null;
    var osdState = { title: null, shown: false };

    function log() { if (window.__filmwebDebug) { console.log.apply(console, ['[Filmweb]'].concat([].slice.call(arguments))); } }

    function assetUrl(icon) { return BASE + '/' + API + '/Assets/' + icon; }

    function injectStyle() {
        if (document.getElementById(STYLE_ID)) { return; }
        var css = [
            '.fwr-block{display:block;position:relative;width:100%;margin:.2em 0 .7em 0;}',
            '.layout-mobile .fwr-block{text-align:center;}',
            '.fwr-badge{display:inline-flex;align-items:center;gap:.55em;padding:.3em .8em .3em .35em;border-radius:2em;background:rgba(255,255,255,.08);border:1px solid rgba(255,192,0,.45);color:inherit!important;text-decoration:none!important;white-space:nowrap;transition:background .15s,border-color .15s}',
            'a.fwr-badge:hover,a.fwr-badge:focus{background:rgba(255,192,0,.16);border-color:rgba(255,192,0,.9)}',
            '.fwr-badge img{height:1.9em;width:1.9em;display:block}',
            '.fwr-value{font-size:1.25em;font-weight:600}',
            '.fwr-max{opacity:.6;font-size:.85em;margin-left:.05em}',
            '.fwr-votes{font-size:.8em;opacity:.65}',
            '.fwr-sep{width:1px;align-self:stretch;background:rgba(255,255,255,.2);margin:.15em .1em}',
            '.fwr-critics-label{font-size:.75em;opacity:.7;text-transform:uppercase;letter-spacing:.04em}',
            '.fwr-src-icon{height:1.25em;width:1.25em;vertical-align:middle;margin-right:.3em}',
            'a.fwr-icon-link{display:inline-flex;align-items:center;color:inherit!important;text-decoration:none!important}',
            '.fwr-osd{display:inline-flex;align-items:center;gap:.4em;margin:.15em 0 .1em 0;font-size:1.05em;opacity:.95}',
            '.fwr-osd img{height:1.3em;width:1.3em;display:block}',
            '.fwr-osd .fwr-votes{font-size:.8em}',
            '.fwr-caption{white-space:normal!important;line-height:1.25;font-size:.85em;max-height:2.6em;overflow:hidden;color:#ffc000}'
        ].join('');
        var style = document.createElement('style');
        style.id = STYLE_ID;
        style.textContent = css;
        document.head.appendChild(style);
    }

    function apiClient() { return window.ApiClient || null; }

    function getJson(path) {
        var client = apiClient();
        if (!client) { return Promise.reject(new Error('no ApiClient')); }
        return client.ajax({ type: 'GET', url: client.getUrl(path), dataType: 'json' });
    }

    function loadSettings() {
        if (settings) { return Promise.resolve(settings); }
        return fetch(BASE + '/' + API + '/ClientSettings', { credentials: 'same-origin' }).then(function (r) { return r.json(); }).then(function (s) {
            settings = s;
            (s.sources || []).forEach(function (src) { sourcesByKey[src.key] = src; });
            return s;
        });
    }

    function itemIdFromHash() {
        var h = window.location.hash || '';
        if (h.indexOf('details') < 0) { return null; }
        var q = h.indexOf('?');
        if (q < 0) { return null; }
        return new URLSearchParams(h.substring(q + 1)).get('id');
    }

    function activeDetailPage() {
        var pages = document.querySelectorAll('#itemDetailPage:not(.hide), .itemDetailPage:not(.hide)');
        return pages.length ? pages[pages.length - 1] : null;
    }

    function findRating(data, key) {
        var list = (data && data.ratings) || [];
        for (var i = 0; i < list.length; i++) { if (list[i].source === key) { return list[i]; } }
        return null;
    }

    function filmwebUrl(data) {
        var r = findRating(data, 'filmweb') || findRating(data, 'filmweb_critics');
        if (r && r.url && /^https:\/\/www\.filmweb\.pl\//i.test(r.url)) { return r.url; }
        return data && data.filmwebId ? 'https://www.filmweb.pl/film?id=' + encodeURIComponent(data.filmwebId) : null;
    }

    // Filmweb's own 0-10 scale with one decimal; a dot, as Jellyfin writes the star value next to it
    function formatValue(v) { return v == null ? '–' : (Math.round(v * 10) / 10).toFixed(1); }

    function formatVotes(v) {
        if (!v) { return ''; }
        if (v >= 1000000) { return (v / 1000000).toFixed(1).replace('.', ',') + ' mln'; }
        if (v >= 1000) { return Math.round(v / 1000) + ' tys.'; }
        return String(v);
    }

    function span(cls, text) {
        var el = document.createElement('span');
        if (cls) { el.className = cls; }
        el.textContent = text;
        return el;
    }

    function logoImg(alt) {
        var img = document.createElement('img');
        img.src = assetUrl('filmweb.png');
        img.alt = alt || 'Filmweb';
        return img;
    }

    // The detail page badge: one link to Filmweb holding the users' rating and (optionally) the critics' rating.
    function buildBadge(data) {
        var user = findRating(data, 'filmweb');
        var critics = settings.showCriticsRating ? findRating(data, 'filmweb_critics') : null;
        if (!user && !critics) { return null; }
        var href = filmwebUrl(data);
        var badge = document.createElement(href ? 'a' : 'span');
        badge.className = 'fwr-badge';
        if (href) {
            badge.href = href;
            badge.target = '_blank';
            badge.rel = 'noopener noreferrer';
            badge.title = data.scope === 'episode' ? 'Zobacz odcinek na Filmwebie' : data.fromSeries ? 'Zobacz serial na Filmwebie' : 'Zobacz na Filmwebie';
        }
        badge.appendChild(logoImg('Filmweb'));
        // an episode shows its own rating; a season, or an episode Filmweb has no rating for, the series' one
        var scopeLabel = scopeText(data);
        if (scopeLabel) { badge.appendChild(span('fwr-critics-label', scopeLabel)); }
        if (user) {
            var value = span('fwr-value', formatValue(user.value));
            value.appendChild(span('fwr-max', '/10'));
            badge.appendChild(value);
            if (user.votes) { badge.appendChild(span('fwr-votes', formatVotes(user.votes) + ' ocen')); }
        }
        if (critics) {
            if (user) { badge.appendChild(span('fwr-sep', '')); }
            badge.appendChild(span('fwr-critics-label', 'Krytycy'));
            badge.appendChild(span('fwr-value', formatValue(critics.value)));
            if (critics.votes) { badge.appendChild(span('fwr-votes', '(' + critics.votes + ')')); }
        }
        return badge;
    }

    function scopeText(data) {
        return data.scope === 'episode' ? 'Odcinek' : data.fromSeries ? 'Serial' : '';
    }

    function iconFor(source, href) {
        var src = sourcesByKey[source] || { name: 'Filmweb' };
        var img = document.createElement('img');
        img.className = 'fwr-src-icon';
        img.src = assetUrl('filmweb.png');
        img.alt = src.name;
        img.title = src.name;
        img.dataset.filmweb = '1';
        if (!href) { return img; }
        var link = document.createElement('a');
        link.className = 'fwr-icon-link';
        link.href = href;
        link.target = '_blank';
        link.rel = 'noopener noreferrer';
        link.title = src.name;
        link.dataset.filmweb = '1';
        link.appendChild(img);
        return link;
    }

    // Swap the star / tomato icons in the misc-info row for the Filmweb logo when Jellyfin shows a Filmweb value.
    function replaceIcons(page, data) {
        if (!settings.replaceRatingIcons) { return; }
        var misc = page.querySelector('.itemMiscInfo-primary');
        if (!misc) { return; }
        var href = filmwebUrl(data);
        var star = misc.querySelector('.starRatingContainer .material-icons, .starRatingContainer .star, .mediaInfoItem .material-icons.star');
        if (data.appliedCommunitySource && star && !star.dataset.filmweb) {
            star.replaceWith(iconFor(data.appliedCommunitySource, href));
        }
        var criticEl = misc.querySelector('.mediaInfoCriticRating');
        if (data.appliedCriticSource && criticEl && !criticEl.dataset.filmweb) {
            criticEl.dataset.filmweb = '1';
            criticEl.classList.remove('mediaInfoCriticRatingFresh', 'mediaInfoCriticRatingRotten');
            // Jellyfin prints the critic field on its 0-100 scale (72); show the Filmweb value instead (7.2)
            var criticRating = findRating(data, data.appliedCriticSource);
            if (criticRating && criticRating.value != null) { criticEl.textContent = formatValue(criticRating.value); }
            criticEl.insertBefore(iconFor(data.appliedCriticSource, href), criticEl.firstChild);
            criticEl.style.paddingLeft = '0';
            criticEl.style.background = 'none';
        }
    }

    function clear(page) {
        page.querySelectorAll('.fwr-block').forEach(function (n) { n.remove(); });
    }

    // The block goes inside the overview card (detailSectionContent): the top of the content column is overlaid by the
    // title ribbon on desktop and custom themes move things around; the card is where text always starts.
    function getBlock(page, misc) {
        var block = page.querySelector('.fwr-block');
        if (!block) {
            block = document.createElement('div');
            block.className = 'fwr-block';
            var card = page.querySelector('.detailSectionContent');
            var content = page.querySelector('.detailPagePrimaryContent') || page.querySelector('.detailPageContent');
            if (card) {
                card.insertBefore(block, card.firstChild);
            } else if (content) {
                content.insertBefore(block, content.firstChild);
            } else {
                var ribbon = misc.closest('.detailRibbon') || misc;
                ribbon.parentNode.insertBefore(block, ribbon.nextSibling);
            }
        }
        return block;
    }

    function render() {
        var page = activeDetailPage();
        var itemId = itemIdFromHash();
        if (!page || !itemId) { return; }
        var misc = page.querySelector('.itemMiscInfo-primary');
        if (!misc) { scheduleRender(250); return; }
        if (page.dataset.filmwebItem === itemId && (page.querySelector('.fwr-block') || lastData[itemId])) {
            // Jellyfin re-renders the misc-info row after the item loads; put the logos back if it did.
            if (lastData[itemId]) { replaceIcons(page, lastData[itemId]); }
            return;
        }
        page.dataset.filmwebItem = itemId;
        currentItemId = itemId;
        clear(page);

        loadSettings().then(function () {
            return getJson(API + '/Items/' + itemId);
        }).then(function (data) {
            if (currentItemId !== itemId || !data) { return; }
            lastData[itemId] = data;
            if (!data.found) { return; }
            injectStyle();
            replaceIcons(page, data);
            if (settings.showRatingsPanel) {
                var badge = buildBadge(data);
                if (badge) { getBlock(page, misc).appendChild(badge); }
            }
        }).catch(function (err) { log('render failed', err); });
    }

    function scheduleRender(delay) {
        clearTimeout(renderTimer);
        renderTimer = setTimeout(render, delay || 120);
    }

    // ---- Video player: the rating under the title in the on-screen display ----

    function activeOsd() {
        var page = document.querySelector('#videoOsdPage:not(.hide)');
        return page ? page.querySelector('.osdMainTextContainer') : null;
    }

    // The OSD URL carries no item id, so the item is read from this device's session on the server.
    function nowPlayingRatingId() {
        var client = apiClient();
        if (!client || typeof client.deviceId !== 'function') { return Promise.resolve(null); }
        return getJson('Sessions?deviceId=' + encodeURIComponent(client.deviceId())).then(function (sessions) {
            var item = sessions && sessions[0] && sessions[0].NowPlayingItem;
            if (!item) { return null; }
            // the server answers for an episode with its own rating, or its series' one when Filmweb has none
            return item.Type === 'Movie' || item.Type === 'Series' || item.Type === 'Episode' ? item.Id : null;
        });
    }

    function renderOsd() {
        var container = activeOsd();
        if (!container) { osdState.title = null; osdState.shown = false; return; }
        var titleEl = container.querySelector('.osdTitle');
        var title = titleEl ? titleEl.textContent : '';
        if (!title) { return; }
        // one lookup per title; only redone when Jellyfin re-rendered the OSD and dropped our element
        if (osdState.title === title && (!osdState.shown || container.querySelector('.fwr-osd'))) { return; }
        osdState.title = title;
        osdState.shown = false;
        container.querySelectorAll('.fwr-osd').forEach(function (n) { n.remove(); });

        loadSettings().then(function (s) {
            if (!s.showInPlayer) { return null; }
            return nowPlayingRatingId();
        }).then(function (id) {
            if (!id) { return null; }
            return lastData[id] ? lastData[id] : getJson(API + '/Items/' + id).then(function (d) { lastData[id] = d; return d; });
        }).then(function (data) {
            if (!data || !data.found || osdState.title !== title) { return; }
            var r = findRating(data, 'filmweb') || findRating(data, 'filmweb_critics');
            if (!r || container.querySelector('.fwr-osd')) { return; }
            injectStyle();
            var el = document.createElement('div');
            el.className = 'fwr-osd';
            el.title = r.source === 'filmweb' ? 'Filmweb' : 'Filmweb – krytycy';
            el.appendChild(logoImg(el.title));
            var osdScope = scopeText(data);
            if (osdScope) { el.appendChild(span('fwr-critics-label', osdScope)); }
            var value = span('fwr-value', formatValue(r.value));
            value.appendChild(span('fwr-max', '/10'));
            el.appendChild(value);
            if (r.votes && r.source === 'filmweb') { el.appendChild(span('fwr-votes', formatVotes(r.votes) + ' ocen')); }
            if (titleEl && titleEl.parentNode === container) {
                container.insertBefore(el, titleEl.nextSibling);
            } else {
                container.appendChild(el);
            }
            osdState.shown = true;
        }).catch(function (err) { log('osd failed', err); osdState.title = null; });
    }

    function scheduleOsd(delay) {
        clearTimeout(osdTimer);
        osdTimer = setTimeout(renderOsd, delay || 300);
    }

    // ---- Home screen: captions under the cards of the Filmweb sections ----

    var sectionsInfo = null;
    function loadSections() {
        if (sectionsInfo) { return Promise.resolve(sectionsInfo); }
        return getJson(API + '/Sections').then(function (list) { sectionsInfo = list || []; return sectionsInfo; });
    }

    function decorateHome() {
        var container = document.querySelector('.homeSectionsContainer');
        if (!container) { return; }
        loadSections().then(function (sections) {
            sections.forEach(function (sec) {
                var el = container.querySelector('.verticalSection.' + sec.id);
                if (!el || el.dataset.filmwebDone === '1') { return; }
                var cards = el.querySelectorAll('.card[data-id]');
                if (!cards.length) { return; }
                el.dataset.filmwebDone = '1';
                var ids = [];
                cards.forEach(function (c) { ids.push(c.dataset.id); });
                var client = apiClient();
                client.ajax({ type: 'POST', url: client.getUrl(API + '/Cards'), dataType: 'json', contentType: 'application/json', data: JSON.stringify({ section: sec.key, itemIds: ids }) }).then(function (res) {
                    var items = (res && res.items) || {};
                    cards.forEach(function (card) {
                        var info = items[card.dataset.id] || items[(card.dataset.id || '').replace(/-/g, '')];
                        if (!info) { return; }
                        var texts = card.querySelectorAll('.cardText');
                        var target = texts.length > 1 ? texts[texts.length - 1] : null;
                        var cap = document.createElement('div');
                        cap.className = 'cardText cardTextCentered cardText-secondary fwr-caption';
                        cap.textContent = info.caption;
                        if (target) { target.replaceWith(cap); } else if (texts.length) { texts[0].parentNode.appendChild(cap); }
                    });
                }).catch(function (err) { log('cards failed', err); el.dataset.filmwebDone = ''; });
            });
        }).catch(function () { /* sections unavailable */ });
    }

    function init() {
        injectStyle();
        document.addEventListener('viewshow', function () { scheduleRender(200); scheduleOsd(500); }, true);
        window.addEventListener('hashchange', function () { scheduleRender(300); });
        var homeTimer = null;
        var observer = new MutationObserver(function () {
            var page = activeDetailPage();
            var id = itemIdFromHash();
            if (page && id) {
                if (page.dataset.filmwebItem !== id) { scheduleRender(150); }
                else if (page.querySelector('.itemMiscInfo-primary .starRatingContainer .material-icons:not([data-filmweb]), .itemMiscInfo-primary .mediaInfoCriticRating:not([data-filmweb])')) { scheduleRender(150); }
            }
            var osd = activeOsd();
            if (osd) {
                var t = osd.querySelector('.osdTitle');
                if (t && t.textContent && (t.textContent !== osdState.title || (osdState.shown && !osd.querySelector('.fwr-osd')))) { scheduleOsd(400); }
            }
            if (document.querySelector('.homeSectionsContainer .card[data-id]')) {
                clearTimeout(homeTimer);
                homeTimer = setTimeout(decorateHome, 400);
            }
        });
        observer.observe(document.body, { childList: true, subtree: true });
        scheduleRender(500);
        log('ready');
    }

    if (document.readyState === 'loading') { document.addEventListener('DOMContentLoaded', init, { once: true }); } else { init(); }
}());
