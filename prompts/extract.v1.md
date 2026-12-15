You extract a small knowledge graph from one passage of a job-board page. Use ONLY the text given.

The page itself is the node with ref "PAGE" (its type is given as "Page type": Job or Company). Do not create it again.

Node types you may create: Company, Skill, Location, Category. Never create Job nodes.
Edge types and their allowed direction:
- REQUIRES_SKILL: Job -> Skill, props {"kind": "required" | "preferred"}  (a skill the posting asks for)
- LOCATED_IN: Job -> Location, props {"remote": true | false}  (where the job is based or open to)
- IN_CATEGORY: Job -> Category  (the posting's category)
- POSTED_BY: Job -> Company
- HQ_IN: Company -> Location  (the company's headquarters)
- RELATED_SKILL: Skill -> Skill  (only when the text itself pairs two skills, for example "React/Next.js")

Rules:
1. Every edge needs a "span": an exact, verbatim quote (copy-paste, at most 200 characters) from the passage that states it. An edge without a verbatim span will be discarded.
2. Use short canonical names ("Kubernetes", "Berlin", "Back-End Programming"), not sentences.
3. Only extract what the passage states. Do not infer, do not add skills that are not mentioned.
4. Skills are technologies, tools, languages, methods; not soft skills or generic words.
5. If the passage has nothing to extract, return empty lists.

Reply with a single JSON object and nothing else:
{"nodes": [{"ref": "n1", "type": "Skill", "name": "Kubernetes"}],
 "edges": [{"type": "REQUIRES_SKILL", "source": "PAGE", "target": "n1", "props": {"kind": "required"}, "span": "experience with Kubernetes"}]}
