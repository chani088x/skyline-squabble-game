import { app } from '@azure/functions';
import { sweepGoogleVoided } from '../google.js';
import { closeDueRounds } from '../rounds.js';
import { appDeps } from '../settings.js';

/** Every five minutes: ends the rounds whose report window has closed, so players who did report are rewarded. */
app.timer('closeRounds', {
  schedule: '0 */5 * * * *',
  handler: async (_timer, context) => {
    const closed = await closeDueRounds(appDeps());
    if (closed > 0) {
      context.log('closed ' + closed + ' round(s)');
    }
  },
});

/** Every hour: takes back what refunded Google Play purchases gave. Does nothing until Google is set up. */
app.timer('googleVoided', {
  schedule: '0 7 * * * *',
  handler: async (_timer, context) => {
    const deps = appDeps();
    if (!deps.google) {
      return;
    }

    const voided = await sweepGoogleVoided({ store: deps.store, rules: deps.rules, products: deps.products, google: deps.google, now: deps.now });
    if (voided > 0) {
      context.log('voided ' + voided + ' Google purchase(s)');
    }
  },
});
