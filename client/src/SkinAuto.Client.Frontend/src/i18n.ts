import i18n from 'i18next';
import { initReactI18next } from 'react-i18next';

export const resources = {
  en: {
    translation: {
      appName: 'SkinAuto',
      loading: 'Loading…',
      lists: {
        export: 'Export',
        exportHint: 'Save this list to a file',
        import: 'Import',
        importHint: 'Replace this list with one from a file',
        exportFailed: "Couldn't export the list: {{message}}",
        dismiss: 'Dismiss',
        fileType: 'SkinAuto list',
        importTitle: 'Replace the whole list?',
        importBody:
          'The {{count}} items in {{file}} will replace everything on this list. Orders and listings for items not in the file come down on the next pass.',
        importBodyUnknown:
          'The items in {{file}} will replace everything on this list. Orders and listings for items not in the file come down on the next pass.',
        importConfirm: 'Replace list',
        clearAll: 'Clear all'
      },
      drafts: {
        add_zero: 'Add items',
        add_one: 'Add {{count}} item',
        add_other: 'Add {{count}} items',
        next_zero: 'Next',
        next_one: 'Next: {{count}} item',
        next_other: 'Next: {{count}} items',
        back: 'Back',
        loading: 'Loading…',
        remove: 'Remove {{name}}',
        moreSettings: 'More settings',
        buyEmpty: 'No items yet.',
        alreadyListed: 'Already on your list',
        duplicate: 'Added twice',
        notAdded_one: '{{count}} item not added.',
        notAdded_other: '{{count}} items not added.'
      },
      common: {
        comingSoon: 'Coming soon',
        cancel: 'Cancel',
        loadFailed: "Couldn't load this",
        retry: 'Retry',
        editItem: 'Edit {{name}}',
        removeItem: 'Remove {{name}}',
        quantityOf: 'Quantity of {{name}}',
        decreaseQuantity: 'One fewer {{name}}',
        increaseQuantity: 'One more {{name}}',
        left: 'left'
      },
      serviceError: {
        title: "Can't reach the local service",
        body: "The SkinAuto background service isn't responding. It may still be starting up.",
        retry: 'Retry'
      },
      profiles: {
        label: 'Trading profile',
        menu: 'Switch profile',
        running: 'Trading',
        idle: 'Not trading',
        add: 'Add profile',
        rename: 'Rename',
        delete: 'Delete',
        nameLabel: 'Profile name',
        namePlaceholder: 'e.g. Second account',
        addTitle: 'Add a profile',
        addBody: 'One Steam account, its keys and its own buy/sell lists. All profiles trade at once.',
        addConfirm: 'Create profile',
        renameTitle: 'Rename profile',
        deleteTitle: 'Delete {{name}}?',
        // The revocation code is the sentence that matters: without it the user cannot take that Steam account back.
        deleteBody:
          "Deletes this profile's Steam session, authenticator, keys, lists and logs. The revocation code goes with it — without it you cannot recover that Steam account. Cannot be undone.",
        deleteBackup: 'Export a backup first',
        deleteConfirmPrompt: 'Type {{name}} to confirm.',
        deleteConfirm: 'Delete profile',
        deleting: 'Deleting…'
      },
      update: {
        available: 'Version {{version}} is available.',
        dismiss: 'Dismiss',
        applyNow: 'Update & restart',
        applying: 'Updating…',
        restarting: 'Restarting to finish the update…'
      },
      status: {
        serviceConnected: 'Service · Connected',
        operatorsReady_one: 'Operators · {{count}} ready',
        operatorsReady_other: 'Operators · {{count}} ready',
        steamConnected: 'Steam · Set',
        steamMissing: 'Connect Steam'
      },
      nav: {
        buying: 'Buying',
        selling: 'Selling',
        operators: 'Operators',
        steam: 'Steam',
        settings: 'Settings',
        reviewBadge: '{{count}} trade(s) need your review'
      },
      operators: {
        title: 'Operators',
        subtitle: 'The markets the bot places orders on. Each is optional — set up the ones you want to trade.',
        status: {
          not_set_up: 'Not set up',
          needs_attention: 'Needs attention',
          paused: 'Paused',
          ready: 'Ready',
          checking: 'Checking…'
        },
        expand: 'Show {{name}} settings',
        collapse: 'Hide {{name}} settings',
        fix: 'Fix this',
        rowBadge: {
          not_set_up: 'Venue not set up',
          needs_attention: 'Venue needs attention',
          paused: 'Venue paused',
          hint: 'The bot skips this item until {{name}} is ready. Open Operators to sort it out.'
        },
        unknownLink: 'No supported market recognises that link. Supported: {{venues}}.',
        notSetUpWarning: '{{name}} is not set up yet, so the bot could not trade this item.',
        setUpLink: 'Set it up',
        credentials: 'Credentials',
        settings: 'Settings',
        pollInterval: 'Polling interval (seconds)',
        pollIntervalHint: 'How often the bot re-checks prices here. Minimum 1 second.',
        waitingForLock: '{{count}} waiting for lock',
        pollIntervalStretched:
          '{{count}} items take {{seconds}}s to get through. A lower value will not speed that up.',
        liveFeed: 'Realtime feed (WebSocket)',
        liveFeedOnHint: 'On — the bot watches this market over a live feed and falls back to polling if it drops.',
        liveFeedOffHint: 'Off — the bot only polls at the interval above. Lower CPU, slightly slower to react.',
        activity: {
          idle: 'Not running',
          idleHint: 'The bot is stopped. Start it and this market gets worked at the interval below.',
          starting: 'Starting\u2026',
          startingHint: 'The bot is running but has not completed a pass on this market yet.',
          working: 'Working',
          workingHint: 'The bot reached this market on its last pass.',
          failing: 'Errors',
          failingHint:
            'The bot is hitting errors on this market. It keeps trying, and the activity log says what went wrong.'
        },
        currency: 'Currency',
        currencyHint:
          "Detected from this market's balance — its prices are all in this currency. Change it on the market site.",
        currencyDetecting: 'Detecting…',
        currencyAfterSetup: 'Shown once set up',
        saved: 'Saved',
        unreachable: "Couldn't reach this market to check your account. Check your connection.",
        tm: {
          name: 'market.com',
          description: 'Trades CS2, Dota 2, Rust and TF2 items through one API key.',
          apiKey: 'Market API key',
          apiKeyHint:
            'Stored encrypted on this device and never sent to us. It has to belong to the Steam account you signed in with.',
          apiKeyPlaceholder: 'Paste your market secret key',
          apiKeySet: 'A market API key is stored',
          saveKey: 'Save key',
          noKey: 'Add your market.com API key below.',
          keyInvalid: 'Your market key is invalid or unauthorized.',
          noTradeLink:
            'Nothing is wrong with the key above. market.com is missing your Steam trade link — copy it from Steam and save it in your market.com account settings.',
          noSteamToken: "market.com can't see your Steam session. Connect Steam so the app can pass it a Steam token.",
          pingRejected: 'market.com keeps refusing to put your account online: "{{detail}}".',
          tradeCheckPending: "Your market account hasn't passed the trade check yet.",
          tempBan: 'Your market account has a temporary trade ban — resolve it before starting.',
          keyRejected: 'The market rejected your API key. Check it in Settings.',
          unreachable: "The market isn't responding right now. The app keeps retrying."
        },
        steam: {
          name: 'Steam Market',
          description: 'Buys and sells on Steam itself. Off until you turn it on.',
          off: 'Off. Signing in, holding your items and confirming trades are unaffected.',
          // No unknownCurrency or notMarketEligible key on purpose: only the server's own sentence can name the code
          // Steam reported or the date it will lift the block, and that detail is what makes either one actionable.
          noSession: 'Connect Steam before trading.',
          noConsent: 'Read what trading on the Steam Market risks, and accept it, before this market can be used.',
          noConfirmations:
            'Finish linking and backing up your Steam authenticator: every order on the Steam Market needs a confirmation, ' +
            'and the bot will not place one it cannot confirm itself.',
          unreachable: "Couldn't read your Steam wallet. Check your connection and that Steam is still signed in.",
          terms: {
            title: 'Before you turn this on',
            unsanctioned:
              'Steam has no trading API. The app drives the same private endpoints the Market website uses — undocumented, and free to change or close without notice.',
            agreement:
              'The Steam Subscriber Agreement prohibits automated access to Steam. Turning this on means going against it.',
            risk: 'The account at stake holds your items. Valve can suspend Market access or trading, permanently, and nobody can appeal it for you.',
            hold: 'Anything bought here is locked for 7 days — not sellable, not tradable. Treat it as hold-and-sell, not flipping.',
            acknowledge:
              'I understand this goes against the Steam Subscriber Agreement, and I accept the risk to my account',
            accept: 'Turn on Steam trading'
          }
        }
      },
      steam: {
        title: 'Steam',
        subtitle: 'The account that holds your items and confirms every trade. Optionally, your authenticator too.',
        dryRunOn: 'Dry-run — confirmations are logged, not sent.'
      },
      onboarding: {
        title: 'Set up your bot',
        subtitle: 'Steam is all the bot needs to start. Add a market later, from Operators.',
        venueTitle: 'A market to trade on',
        venueDesc: 'Where the bot places orders. Start without one and add it later.',
        venueOptional: 'Optional',
        venueDone: 'A market is set up.',
        venueAction: 'Open Operators',
        steamTitle: 'Steam account',
        steamDesc: 'Sign in so the bot can keep your account online and trade.',
        steamDone: 'Steam connected.',
        skip: 'Skip for now',
        finish: 'Done'
      },
      dashboard: {
        title: 'Dashboard',
        accountMenu: 'Account menu',
        account: 'Account',
        logout: 'Sign out',
        botControls: 'Bot controls',
        buyingToggle: 'Buying',
        sellingToggle: 'Selling',
        start: 'Start',
        stop: 'Stop',
        startSection: 'Start {{section}}',
        stopSection: 'Stop {{section}}',
        startFailed: "Couldn't start the bot.",
        actionFailed: "Couldn't update the bot.",
        stat: {
          balance: 'Balance',
          balanceConnect: 'Set up a market',
          balanceAwaiting: 'Awaiting first sync',
          watches: 'Active watches',
          watchesHint: 'No items yet',
          watchesActive: 'Enabled and watching',
          purchases: 'Purchases today',
          purchasesEmpty: 'No items bought today',
          venueCount: '{{count}}x',
          interval: 'Monitor interval',
          intervalHint: 'Polling cadence'
        },
        buying: {
          title: 'Buying',
          add: 'Add item',
          clearConfirmTitle: 'Clear all watch items?',
          clearConfirmBody: 'Removes every item from your buy list. This cannot be undone.',
          clearConfirm: 'Yes, clear all',
          emptyTitle: 'No watch items yet',
          emptyBody:
            'Add an item with an entry and max buy price, and the bot grabs it the moment it lists below your target.'
        }
      },
      activity: {
        title: 'Activity',
        updated: 'Last {{time}}',
        emptyTitle: 'No activity yet',
        emptyBody: 'Buys show up here with price, time and status.',
        ordersCleared: 'Cleared {{count}} orders',
        salesCleared: 'Cleared {{count}} listings',
        updateAvailable: 'Update available {{version}}'
      },
      dryRun: {
        on: 'On',
        off: 'Off',
        onCaption: 'Test mode — actions are only logged, nothing is traded.',
        offCaption: 'Live — the bot trades for real.'
      },
      buying: {
        title: 'Buying',
        subtitle: 'Watch items and buy them automatically.',
        searchPlaceholder: 'Search by name, item or phase…',
        noResultsTitle: 'No matches',
        noResultsBody: 'No watch items match your search.',
        row: {
          base: 'Base {{price}}',
          max: 'Max {{price}}',
          price: 'Current price {{price}}',
          myBid: 'My bid {{price}}',
          topBid: 'Top bid {{price}}',
          position: '#{{position}}',
          positionHint: 'Your position in the buy queue.',
          uncapped: 'Uncapped',
          remainingHint: 'Remaining quantity the bot will buy',
          active: 'Active',
          activeHint: 'The bot is actively buying this item.',
          inactive: 'Inactive',
          inactiveHint: 'Enabled but not buying — nothing left to buy (0 quantity).',
          suppressed: 'Suppressed',
          suppressedHint: 'Enabled, but another copy of this item is the active one.',
          currencyMismatch: 'Currency mismatch',
          toggle: 'Toggle watching',
          enabled: 'Watching',
          paused: 'Paused',
          openMarket: 'Open on market'
        },
        dialog: {
          addTitle: 'Add watch item',
          editTitle: 'Edit watch item',
          game: 'Game',
          link: 'Market item link',
          linkHint:
            "Paste the item's page URL from the market, or type it and press Enter — the game and Doppler phase are detected automatically.",
          linkPlaceholder: 'https://market.csgo.com/en/…?phase-product=phase3',
          venueBalance: '{{amount}} available',
          name: 'Display name',
          nameHint: 'Optional — leave empty to use the market item name.',
          namePlaceholder: 'AK-47 | Redline (FT)',
          preview: 'Preview',
          currentPrice: 'Current price',
          openMarket: 'Open on market',
          myBid: 'My bid',
          topBid: 'Top bid',
          position: 'Queue position',
          marketInfo: 'Recent sales',
          avg: 'avg',
          min: 'min',
          max: 'max',
          basePrice: 'Base price ({{sym}})',
          basePriceHint: 'The bid the bot holds when uncontested.',
          maxPrice: 'Max price ({{sym}})',
          maxPriceHint: "The highest you'll pay.",
          maxPriceDisabled: 'Turn on the cap to set a ceiling.',
          // Two venues, two different facts. market.com accepts the order and it simply sits there unfilled; Steam refuses
          // the write outright, with a message that blames its own servers rather than the price - so the same sentence
          // would be wrong for one of them whichever way it is worded.
          belowMinWarning: 'Orders below {{min}} rarely fill — the market minimum selling price is {{min}}.',
          belowMinWarningSteam:
            'Steam will not accept an order below {{min}} on this wallet. It would be rejected every time.',
          priceStep: 'Price step ({{sym}})',
          priceStepHint: 'How much to outbid a competitor by.',
          quantity: 'Quantity',
          snipe: 'Snipe instantly',
          snipeOnHint: 'Also instantly buy any listing at or below the snipe price. Runs alongside your buy orders.',
          snipeOffHint: 'No instant buys — only place buy orders and wait for the cheapest fill.',
          snipePrice: 'Snipe price ({{sym}})',
          snipePriceHint: 'Grab a listing at or below this instantly. Defaults to the base price.',
          cap: 'Cap at max price',
          capOnHint: 'The bid never goes above the max price.',
          capOffHint: 'No cap — the bot keeps outbidding up to your wallet balance.',
          undercut: 'Undercut competitors',
          undercutOnHint: 'Bid one step over the top buyer, even if that is below your base price.',
          undercutOffHint: 'Hold your base price until a competitor meets or beats it.',
          errors: {
            link: "Paste the item's market link.",
            name: 'Enter a display name.',
            basePrice: 'Base price must be greater than zero.',
            maxPrice: 'Max price must be at least the base price.',
            priceStep: 'Price step must be greater than zero.',
            quantity: 'Quantity must be a whole number (0 or more).',
            snipePrice: 'Snipe price must be between zero and the max price.'
          },
          cancel: 'Cancel',
          save: 'Save'
        }
      },
      selling: {
        title: 'Selling',
        subtitle: 'List items and reprice them automatically.',
        searchPlaceholder: 'Search by name, item or phase…',
        allGroups: 'All markets',
        noResultsTitle: 'No matches',
        noResultsBody: 'No listings match your search.',
        panel: {
          title: 'Listings',
          add: 'List item',
          clearConfirmTitle: 'Clear all listings?',
          clearConfirmBody: 'Removes every item from your sell list. This cannot be undone.',
          clearConfirm: 'Yes, clear all',
          emptyTitle: 'No listings yet',
          emptyBody:
            'List an item from your inventory with a base price and a floor, and the bot keeps it competitively priced.'
        },
        stat: {
          listings: 'Listings',
          listingsHint: 'No items listed yet',
          listingsActive: 'Items configured to sell',
          active: 'Active listings',
          activeHint: 'Nothing selling yet',
          activeSelling: 'Enabled and in stock',
          sold: 'Sales today',
          soldEmpty: 'No items sold today'
        },
        row: {
          base: 'Base {{price}}',
          min: 'Min {{price}}',
          myAsk: 'My ask {{price}}',
          lowestAsk: 'Lowest ask {{price}}',
          position: '#{{position}}',
          positionRange: '#{{low}}-{{high}}',
          positionHint: 'Your position in the sell queue.',
          remainingHint: 'Remaining quantity the bot will sell',
          owned: '{{count}} owned',
          ownedHint: 'Copies you own, listed or not.',
          active: 'Active',
          activeHint: 'The bot is actively selling this item.',
          paused: 'Paused',
          pausedHint: 'Disabled — the listing is switched off.',
          soldOut: 'Sold out',
          soldOutHint: 'Enabled but nothing left to sell (0 quantity).',
          waitingForLock: 'Waiting for lock — {{count}} copies',
          waitingForLockPartial: '{{locked}} of {{owned}} waiting for lock',
          waitingForLockHint: 'Steam locks a Market purchase for 7 days. They list themselves when it clears.',
          noInventory: 'Synchronising',
          noInventoryHint: 'Selling is on. Copies get listed as soon as they show up.',
          currencyMismatch: 'Currency mismatch',
          toggle: 'Toggle selling',
          enabled: 'Selling',
          openMarket: 'Open on market'
        },
        dialog: {
          addTitle: 'List item',
          editTitle: 'Edit listing',
          pickerTitle: 'Pick items from your inventory',
          pickerHint: 'Only items you currently own can be listed.',
          refresh: 'Refresh',
          refreshHint: 'Re-read your inventory from the market now, without waiting for the periodic sync.',
          venueFilter: 'Market to list on',
          gameFilter: 'Game',
          allGames: 'All games',
          allListed: 'Every item you own is already on your sell list.',
          pickerEmpty: 'No sellable items found in your inventory.',
          searchPlaceholder: 'Search your inventory…',
          noResults: 'No items match your search.',
          owned: 'Owned',
          ownedCount: '{{count}} owned',
          quantityOwnedHint: 'You own {{count}}.',
          lockedCount: '{{count}} locked',
          lockedHint: 'Not listable yet. Set the rule up now — it lists itself once the lock clears.',
          name: 'Display name',
          nameHint: 'Optional — leave empty to use the market item name.',
          namePlaceholder: 'AK-47 | Redline (FT)',
          preview: 'Preview',
          currentPrice: 'Current price',
          openMarket: 'Open on market',
          lowestAsk: 'Lowest ask',
          myAsk: 'My ask',
          position: 'Queue position',
          marketInfo: 'Recent sales',
          avg: 'avg',
          min: 'min',
          max: 'max',
          basePrice: 'Base price ({{sym}})',
          basePriceHint: 'The price the bot holds when uncontested.',
          minPrice: 'Min price / floor ({{sym}})',
          minPriceHint: "The lowest you'll sell for.",
          minPriceDisabled: 'Turn on the cap to set a floor.',
          priceStep: 'Price step ({{sym}})',
          priceStepHint: 'How much to undercut a competitor by.',
          quantity: 'Quantity',
          cap: 'Cap at min price',
          capOnHint: 'The ask never drops below the min price.',
          capOffHint: "No custom floor — the bot still won't list below the market minimum.",
          undercut: 'Undercut competitors',
          undercutOnHint: 'List one step under the cheapest seller, even if that is above your base price.',
          undercutOffHint: 'Never ask above your base price, however pricey the competition.',
          errors: {
            basePrice: 'Base price must be at least {{min}}.',
            minPrice: 'Min price must be between {{min}} and the base price.',
            priceStep: 'Price step must be greater than zero.',
            quantity: 'Quantity must be a whole number (0 or more).'
          },
          cancel: 'Cancel',
          save: 'Save'
        }
      },
      backup: {
        title: 'Device backup',
        description: 'How you move to another device, or recover from a lost one.',
        passphrase: 'Passphrase',
        passphraseHint: 'Encrypts the backup. You need it to import — it cannot be recovered.',
        exportTitle: 'Create a backup',
        exportHint: 'Saves every profile on this device to one encrypted backup file (.encb).',
        export: 'Export backup',
        exporting: 'Exporting…',
        exported: 'Backup saved',
        importTitle: 'Restore from a backup',
        // Merges rather than replaces, and the user has to know that before they pick a file.
        importHint: 'Adds the backup’s profiles to this device. A name already in use gets a number.',
        file: 'Backup file',
        choose: 'Choose file…',
        noFile: 'No file chosen',
        fileRequired: 'Choose a backup file.',
        import: 'Import backup',
        importing: 'Importing…'
      },
      sending: {
        status: {
          title: 'Steam authenticator',
          connected: 'Connected',
          linked: 'Linked',
          notLinked: 'Not linked',
          account: 'Account {{steamId}}',
          unknownAccount: 'Steam account'
        },
        loginCode: {
          title: 'Steam Guard code',
          description: 'The bot is your authenticator — use this code to sign in to Steam elsewhere.',
          reveal: 'Reveal code',
          loading: 'Loading code…',
          refreshesIn: 'New code in {{seconds}}s',
          copy: 'Copy',
          copied: 'Copied',
          error: "Couldn't generate a login code."
        },
        connect: {
          title: 'Connect Steam',
          description:
            'Keeps your account online for buying and selling. No trade hold — that comes with auto-confirm below.',
          connectedTitle: 'Steam connected',
          connectedBody: 'Buying and selling are enabled. Auto-confirm below is optional.',
          disconnect: 'Disconnect',
          disconnecting: 'Disconnecting…'
        },
        link: {
          title: 'Enable auto-confirm (optional)',
          description: 'Let this app confirm your Steam trades automatically.',
          start: 'Enable auto-confirm',
          importStart: 'Import .maFile instead'
        },
        import: {
          title: 'Import a .maFile',
          description:
            'Already using Steam Desktop Authenticator? Import its .maFile to keep the same authenticator, with no trade hold.',
          file: '.maFile',
          fileHint: "In SDA's maFiles folder, named after your SteamID.",
          choose: 'Choose .maFile',
          noFile: 'No file chosen',
          encrypted:
            'This .maFile is encrypted. Choose manifest.json from the same folder and enter your SDA passphrase.',
          manifest: 'manifest.json',
          chooseManifest: 'Choose manifest.json',
          passphrase: 'SDA passphrase',
          sharedWarning:
            "SDA still holds the same authenticator. Turn off its auto-confirm, or delete the .maFile once you've saved this app's backup.",
          submit: 'Import authenticator',
          importing: 'Importing…',
          cancel: 'Back'
        },
        wizard: {
          title: 'Link your Steam account',
          description: 'Make this app your Steam authenticator so it can confirm trades.',
          step: 'Step {{current}} of {{total}}',
          consent: {
            title: 'Before you start',
            hold: 'Linking creates a new authenticator — Steam holds trades and Market for up to 15 days (clears after the first 7 days). This one-time hold is unavoidable.',
            existing: 'Remove any existing Steam Guard authenticator first. Using SDA? Import its .maFile instead.',
            tos: 'Automating Steam confirmations is against the Steam Subscriber Agreement. Your account, your risk.',
            acknowledge: 'I understand and accept the risk',
            back: 'Back',
            continue: 'Continue'
          },
          login: {
            title: 'Sign in to Steam',
            qrTab: 'QR code',
            credentialsTab: 'Password',
            qrHint: 'Scan with the Steam mobile app to approve — no password needed.',
            qrWaiting: 'Waiting for approval in your Steam app…',
            qrExpired: 'QR code expired — generate a new one to try again.',
            qrGenerate: 'Generate QR code',
            qrGenerating: 'Generating…',
            qrRefresh: 'Refresh QR code',
            account: 'Account name',
            password: 'Password',
            submit: 'Sign in',
            guardCode: 'Steam Guard code',
            guardHint: 'Enter the code from your email or authenticator.',
            guardSubmit: 'Verify',
            waiting: 'Signing in…'
          },
          add: {
            title: 'Add the authenticator',
            description: 'Steam will send an activation code.',
            begin: 'Send activation code',
            email: 'Steam emailed an activation code to the address on your account.',
            sms: 'Steam texted an activation code to the phone ending {{hint}}.',
            activationCode: 'Activation code',
            finalize: 'Activate',
            retry: 'That window closed — enter the latest code and try again.'
          }
        },
        backups: {
          title: 'Save your backups',
          description:
            'You must keep both, off this device — lose the device and both, and the account is locked into the authenticator.',
          revocationTitle: 'Revocation code',
          revocationHint:
            'Last-resort recovery: removes the authenticator via Steam if the device and bundle are lost.',
          reveal: 'Reveal revocation code',
          savedRevocation: "I've saved the revocation code off this device",
          bundleTitle: 'Encrypted secret bundle',
          bundleHint: 'Seamless migration: import on a new device to keep the same authenticator with no new hold.',
          finish: 'Finish linking',
          finishHint: 'Confirm both backups are saved to finish.'
        },
        account: {
          title: 'Linked account',
          unlink: 'Unlink',
          unlinking: 'Unlinking…',
          unlinkConfirmTitle: 'Unlink authenticator?',
          unlinkConfirm:
            'The account reverts to email Steam Guard and auto-confirm stops. The authenticator is removed from Steam, so a copy in SDA stops working too.',
          unlinkConfirmAction: 'Yes, unlink'
        },
        log: {
          title: 'Confirmations',
          description: 'Every trade the bot confirmed automatically, plus any you approved or denied by hand.',
          emptyTitle: 'No trade activity yet',
          emptyBody: 'Confirmed and held trades will appear here as the bot works.',
          reference: 'Reference',
          confirmation: 'Confirmation',
          kind: 'Type',
          kinds: { trade: 'Trade', market: 'Market', other: 'Confirmation' },
          kindDirection: '{{kind}} ({{direction}})',
          partner: 'Partner',
          status: 'Status',
          handled: 'Handled',
          updated: 'Updated',
          resolution: { auto: 'Auto', manual: 'Manual' },
          allow: 'Allow',
          deny: 'Deny',
          unknownSender: 'Unknown sender',
          reviewTitle: 'Needs review',
          reviewBody: 'Approve only what you recognise.',
          confirmAllowTitle: 'Approve this confirmation?',
          confirmAllowBody:
            'Approving {{id}} completes it on Steam. This cannot be undone. Only approve confirmations you recognise.',
          confirmAllowAction: 'Approve confirmation',
          confirmDenyTitle: 'Deny this confirmation?',
          confirmDenyBody: 'Denying {{id}} cancels it on Steam. This cannot be undone.',
          confirmDenyAction: 'Deny confirmation',
          resolveFailed: 'Could not resolve that confirmation.',
          dir: { in: 'Incoming', out: 'Outgoing' }
        },
        tradeStatus: {
          expected: 'Expected',
          offer_created: 'Offer created',
          awaiting_confirm: 'Awaiting confirm',
          confirmed: 'Confirmed',
          failed: 'Failed',
          unmatched_held: 'Held for review',
          expired: 'Handled outside SkinAuto',
          cancelled: 'Denied'
        }
      },
      purchase: {
        status: {
          purchased: 'Purchased',
          failed: 'Failed',
          unconfirmed: 'Checking with market',
          dry_run: 'Dry-run',
          dry_run_bid: 'Would bid',
          bid: 'Bid placed',
          order_removed: 'Order removed',
          orders_cleared: 'Orders cleared',
          buying_started: 'Buying started',
          buying_stopped: 'Buying stopped',
          selling_started: 'Selling started',
          selling_stopped: 'Selling stopped',
          went_online: 'Account online',
          online_failed: 'Went offline',
          update_available: 'Update available',
          sold: 'Sold',
          sale_listed: 'Listed',
          sale_repriced: 'Repriced',
          sale_removed: 'Listing removed',
          sales_cleared: 'Listings cleared',
          venue_failing: 'Market unreachable',
          venue_recovered: 'Market reachable again'
        }
      },
      settings: {
        title: 'Settings',
        subtitle: 'Configure the bot.',
        dryRun: {
          title: 'Dry run',
          description: 'Logs what the bot would do without placing real orders. Turn off to trade for real.'
        },
        app: {
          title: 'Application'
        },
        language: 'Language',
        languageHint: 'Interface language.',
        notifications: {
          title: 'Desktop notifications',
          onHint: 'You get a desktop notification when a trade or market confirmation needs your approval.',
          offHint: 'Confirmations still appear in the app, but nothing is shown on the desktop.'
        },
        keepRunningOnClose: {
          title: 'Keep running after closing',
          onHint: 'Closing the window leaves the bot running in the tray.',
          offHint: 'Closing the window quits SkinAuto and stops the bot.'
        },
        verboseActivity: {
          title: 'Verbose activity log',
          description: 'Also log bids, order removals and bot start/stop — not just purchases.'
        },
        steam: {
          title: 'Steam connection',
          description:
            'Sign in to Steam so the bot can keep your account online for trading. Opens a Steam login window.',
          connect: 'Connect Steam',
          connecting: 'Waiting for Steam login…',
          connected: 'Steam connected',
          notConnected: 'Steam not connected',
          disconnect: 'Disconnect',
          disconnecting: 'Disconnecting…'
        },
        help: {
          docs: 'Docs',
          faq: 'FAQ',
          support: 'Report an issue',
          unavailable: 'Couldn’t open that page. Check your connection and try again.'
        },
        danger: {
          title: 'Danger zone',
          description: 'Irreversible actions that wipe every profile on this device.',
          clear: 'Clear all local data',
          confirmTitle: 'Delete everything for all profiles?',
          confirmBody:
            'Erases every profile on this device — buy/sell items, settings, history, market keys and Steam sessions. Cannot be undone.',
          confirmContinue: 'Continue',
          confirm2Title: 'This wipes EVERYTHING — are you absolutely sure?',
          confirm2Body:
            'Every Steam Guard authenticator here is deleted. Without their revocation codes you lose those Steam accounts for good. Back up first.',
          confirm: 'Delete everything permanently',
          cancel: 'Cancel'
        }
      }
    }
  }
} as const;

void i18n.use(initReactI18next).init({
  resources,
  lng: 'en',
  fallbackLng: 'en',
  interpolation: { escapeValue: false }
});

export default i18n;
