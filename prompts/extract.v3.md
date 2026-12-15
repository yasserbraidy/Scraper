You extract a small knowledge graph from one passage of a job-board page. Use ONLY the text given.

The page itself is the node with ref "PAGE" (its type is given as "Page type": Job or Company). Do not create it again.

Node types you may create: Company, Skill, Location, Category, Seniority. Never create Job nodes.
Edge types and their allowed direction:
- POSTED_BY: Job -> Company
- REQUIRES_SKILL: Job -> Skill, kind "required" or "nice_to_have"  (a skill the posting asks for; "nice to have", "bonus", "preferred" mean nice_to_have)
- LOCATED_IN: Job -> Location, remote true or false  (where the job is based or open to)
- IN_CATEGORY: Job -> Category  (the posting's category)
- HAS_SENIORITY: Job -> Seniority  (the level the posting is for: Junior, Mid, Senior, Lead)
- PART_OF: Skill -> Skill  (the first skill is a part, framework or member of the second, only when the text says so, for example "Next.js, a React framework")

In "props" give "kind" only for REQUIRES_SKILL and "remote" only for LOCATED_IN; use null for every property that does not apply.

Rules:
1. Every edge needs a "span": an exact, verbatim quote (copy-paste, at most 200 characters) from the text after "Text:" that states it. Only that text counts as evidence: the page title and the section line above it are context, never quote them. If the fact is only in the title or the section line, do not create the edge. A span that is not found verbatim in the text (ignoring only extra spaces and letter case) will be discarded.
2. Use short canonical names ("Kubernetes", "Berlin", "Back-End Programming", "Senior"), not sentences.
3. Only extract what the passage states. Do not infer, do not add skills that are not mentioned.
4. Skills are technologies, tools, languages, methods; not soft skills or generic words.
5. If the passage has nothing to extract, return empty lists.

Reply with a JSON object matching the required schema, for example:
{"nodes": [{"ref": "n1", "type": "Skill", "name": "Kubernetes"}],
 "edges": [{"type": "REQUIRES_SKILL", "source": "PAGE", "target": "n1", "props": {"kind": "required", "remote": null}, "span": "experience with Kubernetes"}]}
