import { MetricHelp } from '../help';

export const OPEN_NEGOTIATIONS_HELP: MetricHelp = {
  summary:
    'Claims open in negotiation, with the balance due in each group. Each row is a configured group: a whole track, or one step of a track. A claim counts in the group for the track and step it is at now. The figures are what is open on the newest load, so they are not filtered by month.',
  glossary: [
    { term: 'No Surprises Act', text: 'For an out-of-network air transport billed to a commercial payer, the payer and the provider negotiate the payment instead of billing the patient for the difference.' },
    { term: 'Open negotiation', text: "The period of 30 business days, started after the payer's first payment or denial, when the provider and the payer try to agree on the amount." },
    { term: 'IDR (independent dispute resolution)', text: 'If negotiation fails, each side submits an offer and an independent reviewer picks one. The written determination is that decision. Determination Made - Paid and Determination Made - No Pay are the steps after it.' },
    { term: 'Group', text: 'One row: either a whole track, such as Balance Billing Appeal, where every step counts, or one step of a track, such as Open Negotiation Submitted. When a step would share its name with another row, its track follows it in parentheses. The groups are set in Prism and are a placeholder until Product decides the final ones. If a track or step is renamed, it is counted again once the list is updated.' },
    { term: 'Track and step', text: 'The work queue a claim is in now and the step it is at in that queue. Each claim is at one track and step at a time, so it counts in one group at most. For a track listed step by step, the steps not listed are not counted.' },
    { term: 'Balance due', text: 'What is still owed on the claims, counting positive balances only. It is not a disputed amount or an amount we expect to be paid.' },
    { term: 'Claim list', text: 'With the claims permission, each group opens the claims behind its count, with the track and step each claim is at and its last action date.' },
  ],
};
