import { useCallback, useEffect, useState } from 'react';
import type { AskMode, AskResponse } from '../../../domain/models';

export interface Turn {
  id: number;
  question: string;
  mode: AskMode;
  result?: AskResponse;
  error?: string;
}

export interface Conversation {
  id: string;
  title: string;
  updatedAt: number;
  turns: Turn[];
}

const KEY = 'scraper.assistant.conversations.v1';
export const MAX_CONVERSATIONS = 30;

/** A conversation is named after its first question. */
export function titleOf(question: string): string {
  const t = question.trim().replace(/\s+/g, ' ');
  return t.length > 60 ? `${t.slice(0, 57)}…` : t;
}

/** Newest first, and capped. */
export function trim(list: Conversation[]): Conversation[] {
  return [...list].sort((a, b) => b.updatedAt - a.updatedAt).slice(0, MAX_CONVERSATIONS);
}

/** For conversations loaded from storage: an answer that never arrived (page closed mid-request) becomes an explicit error instead of a spinner. */
export function normalize(list: Conversation[]): Conversation[] {
  return trim(list).map((c) => ({
      ...c,
      turns: c.turns.map((t) => {
        // An earlier bug saved this message next to a real answer: the answer wins.
        if (t.result) return t.error ? { ...t, error: undefined } : t;
        return t.error ? t : { ...t, error: 'No answer: the page was closed before it arrived.' };
      }),
    }));
}

function read(): Conversation[] {
  try {
    const raw = window.localStorage.getItem(KEY);
    const parsed: unknown = raw ? JSON.parse(raw) : [];
    return Array.isArray(parsed) ? normalize(parsed as Conversation[]) : [];
  } catch {
    return [];
  }
}

function write(list: Conversation[]) {
  try {
    window.localStorage.setItem(KEY, JSON.stringify(list));
  } catch {
    // Storage full or blocked: the conversation still works, it just is not kept.
  }
}

function newId(): string {
  return typeof crypto !== 'undefined' && 'randomUUID' in crypto ? crypto.randomUUID() : `${Date.now()}-${Math.random().toString(16).slice(2)}`;
}

/** All conversations (kept in this browser's local storage) and which one is open. */
export function useConversations() {
  const [list, setList] = useState<Conversation[]>(read);
  const [currentId, setCurrentId] = useState<string | null>(null);

  useEffect(() => write(list), [list]);

  const current = list.find((c) => c.id === currentId) ?? null;

  /** Adds a turn, creating the conversation if none is open. Returns the conversation id. */
  const addTurn = useCallback(
    (turn: Turn, openId: string | null): string => {
      const id = openId ?? newId();
      setCurrentId(id);
      setList((l) => {
        const existing = l.find((c) => c.id === id);
        const next: Conversation = existing
          ? { ...existing, updatedAt: Date.now(), turns: [...existing.turns, turn] }
          : { id, title: titleOf(turn.question), updatedAt: Date.now(), turns: [turn] };
        return trim([next, ...l.filter((c) => c.id !== id)]);
      });
      return id;
    },
    [],
  );

  const patchTurn = useCallback((convId: string, turnId: number, patch: Partial<Turn>) => {
    setList((l) => l.map((c) => (c.id === convId ? { ...c, turns: c.turns.map((t) => (t.id === turnId ? { ...t, ...patch } : t)) } : c)));
  }, []);

  /** Gives a conversation a name of the user's choosing (an empty name falls back to the first question). */
  const rename = useCallback((id: string, title: string) => {
    setList((l) => l.map((c) => (c.id === id ? { ...c, title: title.trim() ? title.trim().slice(0, 80) : titleOf(c.turns[0]?.question ?? '') } : c)));
  }, []);

  const remove = useCallback((id: string) => {
    setList((l) => l.filter((c) => c.id !== id));
    setCurrentId((cur) => (cur === id ? null : cur));
  }, []);

  const clearAll = useCallback(() => {
    setList([]);
    setCurrentId(null);
  }, []);

  return { list, current, currentId, open: setCurrentId, startNew: () => setCurrentId(null), addTurn, patchTurn, rename, remove, clearAll };
}
