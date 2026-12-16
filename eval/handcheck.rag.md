# Hand-check sample

> These 10 answers come from an earlier run than the final eval (`eval/results.rag.json`), not from it: q13 and q20 show the old question wording, and the answers and judge verdicts are from that earlier run.
> Human grades filled in by the reviewer. Judge against human: **9 of 10 agree (90 %)**. Disagreement: q15 (judge correct, human wrong).

Grade each answer yourself (correct / wrong) and compare with the judge.

## q18 (multi-hop)
Question: The Forward Deployed Engineer in Munich is at a company that also has a We Work Remotely profile. How many jobs does that company have there?
Expected: The Munich Forward Deployed Engineer is at Anthropic, which has 19 jobs posted on We Work Remotely.
Answer: The company with the Forward Deployed Engineer in Munich is Camunda, which has 1 job listed on We Work Remotely: "Forward Deployed Engineer" [1][2].
Judge: false The answer provides incorrect company details and job counts.
Human: [ ] correct  [x] wrong

## q24 (multi-hop)
Question: Which Anthropic roles in Munich are for sales, and which one is engineering?
Expected: Enterprise Account Executive, Public Sector, DACH is sales; Forward Deployed Engineer is engineering.
Answer: In Munich, the role for sales is the "Enterprise Account Executive, Public Sector, DACH" [1] and the role for engineering is the "Forward Deployed Engineer" [2].
Judge: true The answer accurately states the roles and their classifications as in the expected answer.
Human: [x] correct  [ ] wrong

## q25 (listing)
Question: List the roles Haut Ai has posted on Arbeitnow.
Expected: Account Executive, Account Manager, Head of Customer Success, Lead Product Manager (Go-to-Market) and Senior Product Designer.
Answer: Haut Ai has posted the following roles on Arbeitnow: 1) Account Manager [1], 2) Account Executive [2], 3) Senior Product Designer [3].
Judge: false The answer is missing 'Head of Customer Success' and 'Lead Product Manager (Go-to-Market)'.
Human: [ ] correct  [x] wrong

## q08 (single-fact)
Question: What salary range does the Design Engineer role at AZAV Pilot offer?
Expected: 50.000 - 60.000 €.
Answer: I can't find this in the crawled job postings.
Judge: false 
Human: [ ] correct  [x] wrong

## q13 (multi-source)
Question: Which companies mentioned on both sites offer remote work: what does We Work Remotely say about Datadog and what does Arbeitnow say about Camunda?
Expected: Datadog (We Work Remotely) lists locations in the USA with Remote options; Camunda (Arbeitnow) has many roles marked Remote.
Answer: We Work Remotely states that Datadog offers remote positions across multiple roles including Senior Sales Engineers and Regional Managers [1]. Arbeitnow mentions that Camunda is fully remote and is transforming into an AI-first organization [2][3].
Judge: false The answer provides extra details but does not confirm the expected information about the remote work options.
Human: [ ] correct  [x] wrong

## q02 (single-fact)
Question: Which city is the AI Full Stack Engineer job at Almedia based in, and what is the salary range?
Expected: Berlin, 80.000 - 130.000 €.
Answer: The AI Full Stack Engineer job at Almedia is based in Berlin, with a salary range of €80K – €130K [1][2].
Judge: true The answer states the correct city and salary range.
Human: [x] correct  [ ] wrong

## q22 (multi-hop)
Question: Which company has the most open Head of Sales roles in Berlin, and which countries do those roles cover?
Expected: Andercore, with Head of Sales, France and Head of Sales - Italy.
Answer: Andercore has the most open Head of Sales roles in Berlin, covering France and Italy [1][2].
Judge: true The answer states the same facts as the expected answer.
Human: [x] correct  [ ] wrong

## q17 (multi-hop)
Question: Which company posted the Detection Engineer role on Arbeitnow, and what other roles has that company posted there?
Expected: Artemis; also Security Research Engineer, Senior Account Executive (Enterprise) and Technology Alliances Manager.
Answer: The Detection Engineer role was posted by Artemis [1]. Other roles posted by Artemis include positions related to detection engineering and contributions to cybersecurity [1].
Judge: false The answer does not provide the specific other roles listed in the expected answer.
Human: [ ] correct  [x] wrong

## q15 (multi-source)
Question: How many jobs do Grafana Labs and Docker have posted on We Work Remotely, in total?
Expected: Grafana Labs 28 and Docker 6: 34 in total.
Answer: Grafana Labs has 28 active job listings on We Work Remotely [1]. Docker has 6 active job listings on We Work Remotely [2].
Judge: true The answer includes the correct job postings for both companies and the total.
Human: [ ] correct  [x] wrong

## q20 (multi-hop)
Question: Which employer of the Fraud Prevention Engineer role is based in Hamburg, and which other Hamburg roles are listed for that kind of company?
Expected: adjoe posted the Fraud Prevention Engineer in Hamburg; other Hamburg roles on Arbeitnow include Optimizer and QA Specialist at ACCELERATED.
Answer: The employer of the Fraud Prevention Engineer role is adjoe, based in Hamburg [1]. There are no other Hamburg roles listed for adjoe in the provided sources [2][3].
Judge: false It incorrectly states that there are no other Hamburg roles listed for adjoe, ignoring the expected roles due to missing key facts.
Human: [ ] correct  [x] wrong
