import { MetricHelp } from '../help';

export const OPEN_NEGOTIATIONS_HELP: MetricHelp = {
  summary:
    'Claims open in the negotiation tracks, with the balance due in each track. A claim counts in the track it is in now. The figures are what is open on the newest load, so they are not filtered by month. The tracks come from a configured list.',
  glossary: [
    { term: 'Track', text: 'The work queue a claim is in now. Only the tracks on the configured negotiation list are counted, and each claim is in one track at a time.' },
    { term: 'Balance due', text: 'What is still owed on the claims, counting positive balances only. It is not a disputed amount or an amount we expect to be paid.' },
    { term: 'Newest load', text: 'The figures show what is open as of the newest data load. The month chosen on the dashboard does not change them.' },
    { term: 'Configured list', text: 'The tracks that count as negotiations are set in Prism. If a track is renamed, it is counted again once the list is updated.' },
    { term: 'Claim list', text: 'With the claims permission, each track opens the claims behind its count, with the step each claim is at and its last action date.' },
  ],
};
