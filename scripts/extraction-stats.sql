-- Stored and rejected model proposals per edge type and page kind (read-only). Used before and after an ontology change.
\pset footer off
\echo '## proposals per page kind and edge type (accepted = evidence rows of model edges, rejected = rejected log rows)'
WITH kinds AS (
  SELECT p.current_version_id AS vid, CASE WHEN p.url ~ '/company/' THEN 'company page' ELSE 'job page' END AS kind
  FROM pages p WHERE p.site_key IN ('weworkremotely', 'arbeitnow')
),
acc AS (
  SELECT k.kind, ed.type AS t, count(*) AS n FROM kg_evidence e JOIN kg_edge ed ON ed.id = e.edge_id JOIN kinds k ON k.vid = e.page_version_id
  WHERE e.span NOT LIKE 'company: %' AND e.span NOT LIKE 'link: %' GROUP BY 1, 2
),
rej AS (
  SELECT k.kind, coalesce(substring(l.error FROM '^[a-z_]+: [A-Za-z0-9]+ -([A-Z_]+)->'), '(no edge type)') AS t, count(*) AS n
  FROM kg_extraction_log l JOIN kinds k ON k.vid = l.page_version_id WHERE l.status = 'rejected' GROUP BY 1, 2
)
SELECT coalesce(acc.kind, rej.kind) AS kind, coalesce(acc.t, rej.t) AS edge_type, coalesce(acc.n, 0) AS accepted, coalesce(rej.n, 0) AS rejected
FROM acc FULL JOIN rej ON acc.kind = rej.kind AND acc.t = rej.t ORDER BY 1, 3 DESC;
\echo '## rejection reasons'
SELECT split_part(error, ':', 1) AS reason, count(*) FROM kg_extraction_log WHERE status = 'rejected' GROUP BY 1 ORDER BY 2 DESC;
\echo '## extraction log status'
SELECT status, count(*) FROM kg_extraction_log GROUP BY 1 ORDER BY 2 DESC;
\echo '## nodes per type'
SELECT type, count(*) FROM kg_node GROUP BY 1 ORDER BY 2 DESC;
\echo '## edges per type'
SELECT type, count(*) FROM kg_edge GROUP BY 1 ORDER BY 2 DESC;
\echo '## seniority nodes'
SELECT n.name, count(ed.id) AS edges FROM kg_node n LEFT JOIN kg_edge ed ON ed.target_id = n.id WHERE n.type = 'Seniority' GROUP BY 1 ORDER BY 2 DESC;
\echo '## totals'
SELECT (SELECT count(*) FROM ai_dead_letters) AS dead_letters, (SELECT round(sum(cost_usd)::numeric, 4) FROM ai_usage) AS cost_usd_total;
