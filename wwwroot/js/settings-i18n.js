(function register(mount) {
    window.addEventListener('it:init-page', mount);
    if (document.currentScript?.dataset.partialPage !== 'true') mount();
})(function mount() {
    'use strict';
    var frame = document.querySelector('.st-frame');
    if (!frame || frame.dataset.languageReady) return;
    frame.dataset.languageReady = 'true';

    var FIL = {
        // Page frame
        'Settings': 'Mga Setting',
        'Search settings': 'Maghanap ng setting',
        'Back to app': 'Bumalik sa app',
        'Settings sections': 'Mga seksyon ng setting',
        'No settings match your search.': 'Walang setting na tumutugma sa hinahanap mo.',
        'Coming soon': 'Malapit na',

        // Sections
        'Security': 'Seguridad',
        'Playback': 'Pagpapatugtog',
        'Audio quality': 'Kalidad ng audio',
        'Display': 'Itsura',
        'Notifications': 'Mga abiso',
        'Library & storage': 'Library at storage',
        'Shortcuts': 'Mga shortcut',
        'Artist tools': 'Mga gamit ng artist',
        'About': 'Tungkol dito',

        // Account
        'Username': 'Username',
        'Used to sign in. Never shown to other people.': 'Ginagamit sa pag-login. Hindi kailanman ipinapakita sa iba.',
        'Always private': 'Laging pribado',
        'Never shown to other people.': 'Hindi kailanman ipinapakita sa iba.',
        'Phone number': 'Numero ng telepono',
        'Always private. Never shown to other people.': 'Laging pribado. Hindi kailanman ipinapakita sa iba.',
        'Full name': 'Buong pangalan',
        'Shown with every track you upload, so it is always public.': 'Lumalabas sa bawat track na ina-upload mo, kaya laging publiko.',
        'College': 'Kolehiyo',
        'Used for Browse by college.': 'Ginagamit sa Browse by college.',
        'Not set': 'Hindi nakatakda',
        'Program': 'Programa',
        'Your course, for example BS Computer Science.': 'Ang kurso mo, halimbawa BS Computer Science.',
        'Birthdate': 'Petsa ng kapanganakan',
        'Private unless you choose Public.': 'Pribado maliban kung piliin mong Publiko.',
        'Pronouns': 'Panghalip',
        'For example she/her, he/him or they/them.': 'Halimbawa she/her, he/him o they/them.',
        'Location': 'Lokasyon',
        'City or area.': 'Lungsod o lugar.',
        'An https:// link.': 'Isang https:// na link.',
        'A short intro, up to 500 characters.': 'Maikling pagpapakilala, hanggang 500 character.',
        'Shown on your public playlists, so it is always public.': 'Ipinapakita sa iyong mga pampublikong playlist, kaya palagi itong pampubliko.',
        'Private': 'Pribado',
        'Public': 'Publiko',
        'Social links': 'Mga social link',
        'Up to 10 links. Each link is private until you set it to Public.': 'Hanggang 10 link. Pribado ang bawat link hanggang itakda mo itong Publiko.',
        'Add link': 'Magdagdag ng link',
        'Save profile': 'I-save ang profile',
        'Who can see this': 'Sino ang makakakita nito',
        'Custom label': 'Sariling label',
        'Link or username': 'Link o username',
        'Who can see this link': 'Sino ang makakakita ng link na ito',
        'Remove link': 'Alisin ang link',
        'Label (for example Portfolio)': 'Label (halimbawa Portfolio)',

        // Language and security
        'Email': 'Email',
        'Change': 'Palitan',
        'Settings language': 'Wika ng Mga Setting',
        'Only the Settings page changes language': 'Ang wika lamang ng pahina ng Mga Setting ang magbabago',
        'Login alerts': 'Mga alerto sa pag-login',
        'Email me when this account signs in from a new browser': 'I-email ako kapag may nag-login sa account na ito mula sa bagong browser',
        'Change password': 'Palitan ang password',
        'Set a password': 'Magtakda ng password',
        'Choose a new password. You stay signed in on this device.': 'Pumili ng bagong password. Mananatili kang naka-login sa device na ito.',
        'You signed in with a linked account. Set a password to also log in with your email.': 'Nag-login ka gamit ang naka-link na account. Magtakda ng password para makapag-login din gamit ang email mo.',
        'Current password': 'Kasalukuyang password',
        'New password': 'Bagong password',
        'Confirm new password': 'Kumpirmahin ang bagong password',
        'Update password': 'I-update ang password',
        'Set password': 'Itakda ang password',
        'On': 'Naka-on',
        'Off': 'Naka-off',
        'Add a second step when you log in, using an authenticator app.': 'Magdagdag ng pangalawang hakbang sa pag-login gamit ang authenticator app.',
        'Set up': 'I-set up',
        'New recovery codes': 'Bagong recovery code',
        'Reset app': 'I-reset ang app',
        'Turn off': 'I-off',
        'Connected accounts': 'Mga naka-link na account',
        'No accounts are linked.': 'Walang naka-link na account.',
        'Manage': 'Pamahalaan',
        'Sign out everywhere': 'Mag-sign out sa lahat ng device',
        'Log out of every device, including this one. Use this if you lost a phone or used a shared computer.': 'Mag-log out sa bawat device, kasama ang isang ito. Gamitin ito kung nawala ang telepono mo o gumamit ka ng shared na computer.',

        // Playback and audio
        'When the queue ends, keep going with a song of the same genre': 'Kapag tapos na ang pila, magpatuloy sa kantang kapareho ng genre',
        'Blend the end of a song into the next (0 = off)': 'Pagsamahin ang dulo ng kanta at ang susunod (0 = patay)',
        'Gapless playback': 'Tuloy-tuloy na pagpapatugtog',
        'Start the next song a split second early to remove silence': 'Simulan nang bahagyang mas maaga ang susunod na kanta para mawala ang katahimikan',
        'Normalize volume': 'I-normalize ang lakas ng tunog',
        'Even out loud and quiet parts so songs sound equally loud': 'Pantayin ang malakas at mahinang bahagi para pareho ang lakas ng mga kanta',
        'Trending shows each artist once and rotates them daily instead of ranking by plays': 'Isang beses lang lalabas ang bawat artist sa Trending at iikot araw-araw, sa halip na ayusin ayon sa dami ng play',
        'Default repeat': 'Default na pag-ulit',
        'What happens when the queue ends': 'Ano ang mangyayari kapag tapos na ang pila',
        'All': 'Lahat',
        'One': 'Isa',
        'Preset sound profile': 'Handang profile ng tunog',
        'Bass boost': 'Dagdag-bass',
        'Vocal': 'Boses',
        'Mono audio': 'Mono audio',
        'Play the same sound in both ears': 'Pareho ang tunog sa magkabilang tainga',

        // Display
        'Theme': 'Tema',
        'Choose light or dark': 'Pumili ng maliwanag o madilim',
        'Dark': 'Madilim',
        'Light': 'Maliwanag',
        'Spinning vinyl': 'Umiikot na vinyl',
        'Animate the record while music plays': 'Paikutin ang plaka habang tumutugtog ang musika',
        'Density': 'Espasyo',
        'How tightly lists are packed': 'Gaano kasiksik ang mga listahan',
        'Comfortable': 'Maluwag',
        'Compact': 'Siksik',
        'Text size': 'Laki ng teksto',
        'Scales text and the whole interface': 'Nililiitan o nilalakihan ang teksto at buong interface',
        'Open Now playing panel automatically': 'Awtomatikong buksan ang Now playing',
        'Show the Now playing panel when a song starts': 'Ipakita ang Now playing panel kapag nagsimula ang kanta',

        // Notifications
        'New releases': 'Mga bagong labas',
        'From artists you follow': 'Mula sa mga artist na sinusundan mo',
        'Dedications for me': 'Mga dedikasyon para sa akin',
        'When someone dedicates a song to you': 'Kapag may nag-dedicate ng kanta sa iyo',
        'Gig reminders': 'Paalala sa mga gig',
        'Before events from artists you follow': 'Bago ang mga event ng mga artist na sinusundan mo',
        'Product updates': 'Mga update sa produkto',
        'News about new IskolarTunes features': 'Balita tungkol sa mga bagong feature ng IskolarTunes',
        'How often we email you': 'Gaano kadalas ka namin i-e-email',
        'Never': 'Hindi kailanman',
        'Weekly': 'Lingguhan',
        'Monthly': 'Buwanan',

        // Privacy
        'Private session': 'Pribadong session',
        'Listen without it showing in your activity': 'Makinig nang hindi ito lumalabas sa aktibidad mo',
        'Share listening activity': 'Ibahagi ang aktibidad sa pakikinig',
        'Let friends see what you play': 'Hayaang makita ng mga kaibigan ang pinapatugtog mo',
        'Profile visibility': 'Visibility ng profile',
        'Who can see your profile': 'Sino ang makakakita ng profile mo',
        'Everyone': 'Sinuman',
        'Only me': 'Ako lang',
        'Show favorites on profile': 'Ipakita ang mga paborito sa profile',
        'Let others see your liked songs': 'Hayaang makita ng iba ang mga na-like mong kanta',
        'Dedicate anonymously by default': 'Anonymous ang dedikasyon bilang default',
        'Hide your name on new dedications': 'Itago ang pangalan mo sa mga bagong dedikasyon',
        'Allow dedications to me': 'Payagan ang dedikasyon para sa akin',
        'Let others dedicate songs to you': 'Hayaang mag-dedicate ng kanta ang iba sa iyo',
        'Allow explicit content': 'Payagan ang explicit na nilalaman',
        'Show songs marked explicit': 'Ipakita ang mga kantang may markang explicit',

        // Library
        'Library view': 'Itsura ng library',
        'How your library is laid out': 'Paano nakaayos ang library mo',
        'List': 'Listahan',
        'Sort library by': 'Ayusin ang library ayon sa',
        'Default order': 'Default na ayos',
        'Recents': 'Pinakabago',
        'Alphabetical': 'Alpabeto',
        'Creator': 'Gumawa',
        'Pin Liked songs first': 'Unahin ang mga Liked na kanta',
        'Show your liked songs above your playlists': 'Ipakita ang mga na-like mong kanta sa itaas ng mga playlist mo',

        // Accessibility and shortcuts
        'Reduce motion': 'Bawasan ang galaw',
        'Turn off animations': 'Patayin ang mga animation',
        'High contrast': 'Mataas na contrast',
        'Stronger colors and borders': 'Mas matingkad na kulay at hangganan',
        'Announce track changes': 'Ianunsyo ang pagpalit ng kanta',
        'Tell screen readers when a new song starts': 'Sabihin sa mga screen reader kapag may bagong kantang nagsimula',
        'Always show focus outlines': 'Palaging ipakita ang focus outline',
        'Make keyboard focus easy to see': 'Gawing madaling makita ang focus ng keyboard',
        'Keyboard shortcuts': 'Mga keyboard shortcut',
        'Turn the shortcuts below on or off': 'I-on o i-off ang mga shortcut sa ibaba',
        'Play or pause (after you start a song)': 'Play o pause (pagkatapos magsimula ng kanta)',
        'Next song': 'Susunod na kanta',
        'Previous song': 'Nakaraang kanta',
        'Shuffle on or off': 'I-on o i-off ang shuffle',
        'Like or unlike': 'Like o unlike',
        'Mute or unmute': 'I-mute o i-unmute',
        'Back or forward 5 seconds': 'Umatras o umabante ng 5 segundo',
        'Volume up or down': 'Lakasan o hinaan ang volume',

        // Artist tools
        'Default genre': 'Default na genre',
        'Pre-filled on new uploads': 'Nakapunan na sa mga bagong upload',
        'Show play counts': 'Ipakita ang bilang ng play',
        'Let listeners see how often a song is played': 'Hayaang makita ng mga nakikinig kung ilang beses pinatugtog ang kanta',
        'Allow dedications on my songs': 'Payagan ang dedikasyon sa mga kanta ko',
        'Let people dedicate your songs': 'Hayaang mag-dedicate ang mga tao ng mga kanta mo',

        // Advanced and about
        'Export my data': 'I-export ang data ko',
        'Download your account, profile, links, settings and uploads as one JSON file.': 'I-download ang account, profile, link, setting at upload mo bilang isang JSON file.',
        'Download': 'I-download',
        'Reset settings': 'I-reset ang mga setting',
        'Put every setting back to its default. Your profile and uploads are not changed.': 'Ibalik sa default ang lahat ng setting. Hindi mababago ang profile at mga upload mo.',
        'Reset': 'I-reset',
        'Delete account': 'Burahin ang account',
        'Permanently delete your account. This cannot be undone.': 'Permanenteng burahin ang account mo. Hindi na ito maibabalik.',
        'Enter your password to confirm.': 'Ilagay ang password mo para kumpirmahin.',
        'Type your email address to confirm.': 'I-type ang email address mo para kumpirmahin.',
        'Permanently delete': 'Burahin nang tuluyan',
        'A music app for PUP Manila students.': 'Isang music app para sa mga estudyante ng PUP Manila.',
        'Course project': 'Proyekto sa kurso',
        'Built with ASP.NET Core MVC for COMP 019, Application Development and Emerging Technologies.': 'Ginawa gamit ang ASP.NET Core MVC para sa COMP 019, Application Development and Emerging Technologies.',
        'Privacy policy': 'Patakaran sa privacy',
        'How your information is handled.': 'Paano pinangangasiwaan ang impormasyon mo.',
        'Read': 'Basahin',

        // Messages
        'Saved': 'Na-save',
        'Profile saved': 'Na-save ang profile',
        'Password updated': 'Na-update ang password',
        'Could not save. Please try again.': 'Hindi ma-save. Subukan ulit.',
        'Please check your entries.': 'Pakisuri ang mga inilagay mo.',
        'Fix the highlighted fields.': 'Ayusin ang mga naka-highlight na field.',
        'Could not update the password.': 'Hindi ma-update ang password.',
        'Could not delete the account.': 'Hindi mabura ang account.',
        'Sign out of every device, including this one?': 'Mag-sign out sa bawat device, kasama ang isang ito?',
        'Reset all settings to their defaults?': 'I-reset ang lahat ng setting sa default?',
        'Enter your full name.': 'Ilagay ang buong pangalan mo.',
        'Use 2 to 100 characters.': 'Gumamit ng 2 hanggang 100 character.',
        'Choose a college from the list.': 'Pumili ng kolehiyo mula sa listahan.',
        'Enter a real birthdate.': 'Maglagay ng totoong petsa ng kapanganakan.',
        'Enter a value.': 'Maglagay ng value.',
        'Enter a valid link.': 'Maglagay ng wastong link.',
        'Links must start with https://': 'Dapat magsimula sa https:// ang mga link',
        'Links must start with http:// or https://': 'Dapat magsimula sa http:// o https:// ang mga link',
        'Enter a link to a public website.': 'Maglagay ng link sa pampublikong website.',
        'Remove special control characters.': 'Alisin ang mga espesyal na control character.',
        'Choose a platform.': 'Pumili ng platform.',
        'Give this link a label (up to 30 characters).': 'Lagyan ng label ang link na ito (hanggang 30 character).',
        'Enter a valid phone number.': 'Maglagay ng wastong numero ng telepono.',
        'Enter your current password.': 'Ilagay ang kasalukuyang password.',
        'Enter a new password.': 'Maglagay ng bagong password.',
        'The passwords do not match.': 'Hindi magkapareho ang mga password.',
        'That password is not correct.': 'Mali ang password na iyon.',
        'Type your email address exactly.': 'I-type nang eksakto ang email address mo.',
        'Discord usernames use 2 to 32 letters, numbers, underscores or periods.': 'Ang Discord username ay may 2 hanggang 32 letra, numero, underscore o tuldok.',
        'Telegram usernames use 5 to 32 letters, numbers or underscores.': 'Ang Telegram username ay may 5 hanggang 32 letra, numero o underscore.'
    };

    var PATTERNS = [
        [/^You have (\d+) recovery codes left\. Generate new ones soon\.$/, 'May natitira kang $1 recovery code. Gumawa ng bago sa lalong madaling panahon.'],
        [/^You have (\d+) recovery codes left\.$/, 'May natitira kang $1 recovery code.'],
        [/^Linked: (.+)$/, 'Naka-link: $1'],
        [/^Version (.+)$/, 'Bersyon $1'],
        [/^Use at most (\d+) characters\.$/, 'Gumamit ng hindi hihigit sa $1 character.'],
        [/^You can add up to (\d+) links\.$/, 'Hanggang $1 link lang ang puwede mong idagdag.'],
        [/^You can add up to (\d+) Other links\.$/, 'Hanggang $1 Other na link lang ang puwede mong idagdag.'],
        [/^You already added (.+)\. Use Other for more\.$/, 'Naidagdag mo na ang $1. Gamitin ang Other para sa iba pa.'],
        [/^This must be a (.+) link \(for example (.+)\)\.$/, 'Dapat ay $1 link ito (halimbawa $2).']
    ];

    var ATTRS = ['placeholder', 'aria-label', 'title', 'data-confirm'];
    var SKIP = { SCRIPT: 1, STYLE: 1, TEXTAREA: 1, TEMPLATE: 1 };

    var originalText = new Map();
    var originalAttr = new Map();
    var originalSearch = new Map();
    var originalTitle = document.title;
    var active = false;

    function lookup(text) {
        var key = text.trim();
        if (!key) return null;
        var out = null;
        if (Object.prototype.hasOwnProperty.call(FIL, key)) {
            out = FIL[key];
        } else {
            for (var i = 0; i < PATTERNS.length; i++) {
                if (PATTERNS[i][0].test(key)) { out = key.replace(PATTERNS[i][0], PATTERNS[i][1]); break; }
            }
        }
        if (out === null) return null;
        return text.replace(key, function () { return out; });
    }

    function translateText(node) {
        var p = node.parentNode;
        if (!p || SKIP[p.nodeName]) return;
        var out = lookup(node.nodeValue);
        if (out === null || out === node.nodeValue) return;
        if (!originalText.has(node)) originalText.set(node, node.nodeValue);
        node.nodeValue = out;
    }

    function translateAttrs(el) {
        ATTRS.forEach(function (a) {
            var v = el.getAttribute(a);
            if (!v) return;
            var out = lookup(v);
            if (out === null || out === v) return;
            var saved = originalAttr.get(el) || {};
            if (!(a in saved)) saved[a] = v;
            originalAttr.set(el, saved);
            el.setAttribute(a, out);
        });
    }

    function translateTree(root) {
        if (root.nodeType === 3) { translateText(root); return; }
        if (root.nodeType !== 1 || SKIP[root.nodeName]) return;
        var walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
        var nodes = [];
        var n;
        while ((n = walker.nextNode())) nodes.push(n);
        nodes.forEach(translateText);
        translateAttrs(root);
        root.querySelectorAll('*').forEach(translateAttrs);
    }

    // Let the search box find rows by their Filipino words too.
    function refreshSearch() {
        document.querySelectorAll('.st-row').forEach(function (row) {
            if (!originalSearch.has(row)) originalSearch.set(row, row.getAttribute('data-search') || '');
            row.setAttribute('data-search', originalSearch.get(row) + ' ' + row.textContent.toLowerCase());
        });
    }

    function restoreAll() {
        originalText.forEach(function (orig, node) { node.nodeValue = orig; });
        originalText.clear();
        originalAttr.forEach(function (saved, el) {
            Object.keys(saved).forEach(function (a) { el.setAttribute(a, saved[a]); });
        });
        originalAttr.clear();
        originalSearch.forEach(function (orig, row) { row.setAttribute('data-search', orig); });
        originalSearch.clear();
        document.title = originalTitle;
    }

    // Text added later (the toast, error messages, new link rows) is translated as it appears.
    var observer = new MutationObserver(function (records) {
        records.forEach(function (r) {
            r.addedNodes.forEach(function (node) { translateTree(node); });
        });
        refreshSearch();
    });

    function setLang(code) {
        var want = String(code) === '1';
        if (want === active) return;
        active = want;
        frame.setAttribute('lang', want ? 'fil' : 'en');

        if (want) {
            translateTree(frame);
            document.title = originalTitle.replace('Settings', 'Mga Setting');
            refreshSearch();
            observer.observe(frame, { childList: true, subtree: true });
        } else {
            observer.disconnect();
            restoreAll();
        }
    }

    function current() {
        try { return window.itPrefs ? window.itPrefs.read().lang : undefined; } catch (e) { return undefined; }
    }

    setLang(current());
    function syncLanguage() { setLang(current()); }
    window.addEventListener('it-prefs', syncLanguage);
    window.addEventListener('it:before-swap', function () {
        observer.disconnect();
        window.removeEventListener('it-prefs', syncLanguage);
    }, { once: true });
});
