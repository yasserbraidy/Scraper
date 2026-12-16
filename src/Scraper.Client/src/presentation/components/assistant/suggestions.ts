import { useState } from 'react';

/** Questions that the crawled data can answer (taken from the evaluation set, each checked against the stored pages). */
export const ASK_SUGGESTIONS = [
  'How many jobs does Anthropic have posted on We Work Remotely?',
  'What salary range does the Principal Field Engineer role at Exa offer?',
  'Where is Duolingo headquartered, and how many jobs does it have posted?',
  "Is Kubernetes a must-have for Camunda's Senior Site Reliability Engineer role?",
  'Which sites list jobs at Anthropic, and which has more?',
  'Compare the number of jobs Coinbase and Databricks have posted on We Work Remotely.',
  'Which Anthropic roles in Munich are for sales, and which is engineering?',
  'List the roles Haut Ai has posted on Arbeitnow.',
  'Which company hires an Agent Security Engineer in Berlin?',
  'In which city is the Senior SAP Consultant role at Belmont Lavan Ltd located?',
];

export const SEARCH_SUGGESTIONS = [
  'kubernetes',
  'python remote',
  'react typescript',
  'machine learning',
  'site reliability engineer',
  'salary range',
  'Berlin',
  'account executive',
  'security engineer',
  'data engineer',
];

export const GRAPH_SUGGESTIONS = ['Kubernetes', 'Anthropic', 'Camunda', 'Berlin', 'Python', 'Coinbase', 'Datadog', 'Munich', 'Docker', 'Duolingo'];

/** n distinct items in random order. */
export function pick<T>(list: readonly T[], n: number): T[] {
  const copy = [...list];
  for (let i = copy.length - 1; i > 0; i--) {
    const j = Math.floor(Math.random() * (i + 1));
    [copy[i], copy[j]] = [copy[j], copy[i]];
  }
  return copy.slice(0, n);
}

/** A random handful of a list, new on every call of `shuffle`. */
export function useSuggestions(list: readonly string[], n = 3): [string[], () => void] {
  const [items, setItems] = useState(() => pick(list, n));
  return [items, () => setItems(pick(list, n))];
}
