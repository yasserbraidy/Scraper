-- Safety gate of the AI pipeline run (psql variable :since = ISO timestamp of the run start).
-- Job pages only: company profile pages are skipped by the extraction (no model call) and are left out.
WITH job_versions AS (
  SELECT v.id FROM page_versions v JOIN pages p ON p.id = v.page_id
  WHERE v.id = p.current_version_id AND p.url !~ '/company/'
),
rejected AS (
  SELECT count(*) AS n FROM kg_extraction_log l JOIN job_versions j ON j.id = l.page_version_id WHERE l.status = 'rejected'
),
accepted AS (
  -- model edge proposals that passed validation: their evidence rows (not the company-field and link-table edges)
  SELECT count(*) AS n FROM kg_evidence e JOIN job_versions j ON j.id = e.page_version_id
  WHERE e.span NOT LIKE 'company: %' AND e.span NOT LIKE 'link: %'
)
SELECT 'job_pages_indexed', count(DISTINCT c.page_version_id) FROM page_chunks c JOIN job_versions j ON j.id = c.page_version_id WHERE c.is_current
UNION ALL SELECT 'chunks', count(*) FROM page_chunks WHERE is_current
UNION ALL SELECT 'embeddings', count(*) FROM chunk_embeddings
UNION ALL SELECT 'company_pages_skipped', count(*) FROM kg_extraction_log WHERE status = 'skipped' AND error LIKE 'company profile page%'
UNION ALL SELECT 'kg_node', count(*) FROM kg_node
UNION ALL SELECT 'kg_edge', count(*) FROM kg_edge
UNION ALL SELECT 'kg_evidence', count(*) FROM kg_evidence
UNION ALL SELECT 'job_page_rejected_proposals', n FROM rejected
UNION ALL SELECT 'job_page_accepted_proposals', n FROM accepted
UNION ALL SELECT 'job_page_rejection_rate_pct', CASE WHEN (SELECT n FROM rejected) + (SELECT n FROM accepted) = 0 THEN 0 ELSE round(100.0 * (SELECT n FROM rejected) / ((SELECT n FROM rejected) + (SELECT n FROM accepted)), 1) END
UNION ALL SELECT 'new_dead_letters_since_start', count(*) FROM ai_dead_letters WHERE failed_at >= :'since'::timestamptz
UNION ALL SELECT 'cost_usd_since_start', coalesce(round(sum(cost_usd)::numeric, 5), 0) FROM ai_usage WHERE at >= :'since'::timestamptz
UNION ALL SELECT 'cost_usd_total', coalesce(round(sum(cost_usd)::numeric, 5), 0) FROM ai_usage;
