# Merge check: 20 random entity merges (hand check)

Source: `kg_merge_log` of the database in `db/dump.sql.gz` (87 merges: exact 64, llm 14, alias 9). 20 rows drawn at random, so the rules appear roughly in proportion; `exact` merges are the least risky.
For each row: the node that was kept, the name that was merged into it, the rule, and one stored evidence span that contains each name (from `kg_evidence`, on edges of the kept node).
Tick **Human** after reading: correct = the two names are the same real-world entity; wrong = they are different entities.

**Reading note (found while generating this file):** 14 of the 20 sampled rows are `Job` nodes whose stored name carries listing-card text from the We Work Remotely page (age, company, "HQ: ...", contract type, salary), for example "Online English Teacher 18d Native Camp HQ: Japan ...". The merge joins the clean title to that long name. Such a name is often not found verbatim in the evidence text, which is why many snippet lines say so. The merges look right (same job), but the long names are a defect of the extraction (job names are not cleaned), not something the merge check measures.

## 1. Job: "Telehealth Therapist (Remote, Maryland license) 7d Folio HQ: San Francisco, CA Contract $50,000 - $74,999 USD 🇺🇸 United States of America" merged into "Telehealth Therapist (Remote, Maryland license)"

- Rule: `exact`
- Kept name snippet: (no stored evidence span or evidence chunk contains this exact name)
- Merged name snippet: (no stored evidence span or evidence chunk contains this exact name)
- Human: [ ] correct   [ ] wrong

## 2. Job: "Online English Teacher" merged into "Online English Teacher 18d Native Camp HQ: Japan Featured Contract Anywhere in the World"

- Rule: `exact`
- Kept name snippet: (no stored evidence span or evidence chunk contains this exact name)
- Merged name snippet: https://weworkremotely.com/remote-jobs/native-camp-online-english-teacher-37 | .... Join us today to experience the benefits that we provide. ONLINE ENGLISH TEACHER (Home-Based job position) What we offer: ・Complete flexibility (24/7) ・100% remote ・Easy-to-follow teaching materials provided ・No minimu...
- Human: [ ] correct   [ ] wrong

## 3. Skill: "Excel" merged into "Microsoft Excel"

- Rule: `llm`
- Kept name snippet: https://www.arbeitnow.com/jobs/companies/access-destination-services/remote-portfolio-accountant-384566 | Proficiency in Microsoft Excel
- Merged name snippet: https://weworkremotely.com/remote-jobs/aecom-proposal-specialist-iii | A strong working knowledge of Adobe Creative Cloud, including InDesign and Acrobat, as well as Microsoft Word, Excel and PowerPoint.
- Human: [ ] correct   [ ] wrong

## 4. Job: "Customer Happiness Advocate (Remote - Canada)" merged into "Customer Happiness Advocate (Remote - Canada) 13d Boosted listing Turtles HQ: Finland Boosted Full-Time 🇨🇦 Canada"

- Rule: `exact`
- Kept name snippet: (no stored evidence span or evidence chunk contains this exact name)
- Merged name snippet: https://weworkremotely.com/remote-jobs/turtles-customer-happiness-advocate-remote-canada | ...h an office in Helsinki, Finland and remote teams globally. Customer Happiness Advocate (Remote - Canada) Job description Are you looking to join a high growth tech company? Are you passionate about people? Then we are l...
- Human: [ ] correct   [ ] wrong

## 5. Skill: "Artificial Intelligence" merged into "artificial intelligence (AI)"

- Rule: `llm`
- Kept name snippet: https://weworkremotely.com/remote-jobs/gitlab-intermediate-backend-engineer | you'll use artificial intelligence (AI) as a genuine part of your daily engineering work
- Merged name snippet: https://weworkremotely.com/remote-jobs/gitlab-intermediate-backend-engineer | you'll use artificial intelligence (AI) as a genuine part of your daily engineering work
- Human: [ ] correct   [ ] wrong

## 6. Location: "München" merged into "Munich"

- Rule: `alias`
- Kept name snippet: https://www.arbeitnow.com/jobs/companies/agilerobotsse/senior-full-stack-developer-munich-bavaria-147876 | Munich
- Merged name snippet: https://www.arbeitnow.com/jobs/companies/alexander-thamm-gmbh/principal-devops-engineer-munich-223016 | Standorte in München
- Human: [ ] correct   [ ] wrong

## 7. Job: "Senior / Staff Threat Intelligence Analyst, Hacks" merged into "Senior / Staff Threat Intelligence Analyst, Hacks 26d TRM Labs HQ: United States Full-Time $100,000 or more USD 🇬🇧 United Kingdom of Great Britain and Northern Ireland 🇸🇬 Singapore 🇺🇸 United Sta"

- Rule: `exact`
- Kept name snippet: (no stored evidence span or evidence chunk contains this exact name)
- Merged name snippet: (no stored evidence span or evidence chunk contains this exact name)
- Human: [ ] correct   [ ] wrong

## 8. Location: "Deutschland" merged into "Germany"

- Rule: `alias`
- Kept name snippet: https://weworkremotely.com/company/fivetran | Fivetran HQ: Remote, Germany, EMEA
- Merged name snippet: https://www.arbeitnow.com/jobs/companies/alpha-software-gmbh/software-engineer-backend-security-und-infrastruktur-100-remote-berlin-432356 | Du sprichst mindestens verhandlungssicheres Deutsch und wohnst in Deutschland.
- Human: [ ] correct   [ ] wrong

## 9. Job: "Customer Service Agent - Fully Remote" merged into "Customer Service Agent - Fully Remote 3d Disabled Veteran Solutions HQ: Elizabethtown, Pennsylvania, United States Full-Time USA Only"

- Rule: `exact`
- Kept name snippet: (no stored evidence span or evidence chunk contains this exact name)
- Merged name snippet: (no stored evidence span or evidence chunk contains this exact name)
- Human: [ ] correct   [ ] wrong

## 10. Job: "DeFi Trader" merged into "DeFi Trader 8d Boosted listing Acera HQ: Populierestraat 18/A,9550Herzele BoostedFeatured Full-Time $50,000 - $74,999 USD Anywhere in the World"

- Rule: `exact`
- Kept name snippet: (no stored evidence span or evidence chunk contains this exact name)
- Merged name snippet: https://weworkremotely.com/remote-jobs/acera-defi-trader | ...chain technology, and market analysis. We are looking for a DeFi trader to support our trading activities through market research, network analysis, and assessment of decentralized trading opportunities. This position is...
- Human: [ ] correct   [ ] wrong

## 11. Job: "Help Desk Technician (Tier 3) 4d Chenega Advanced Solutions and Intelligence Services, LLC HQ: Lorton, Virginia, United States Full-Time $75,000 - $99,999 USD USA Only" merged into "Help Desk Technician (Tier 3)"

- Rule: `exact`
- Kept name snippet: https://weworkremotely.com/remote-jobs/chenega-advanced-solutions-and-intelligence-services-llc-help-desk-technician-tier-3 | ...Help Desk Technician (Tier 3) Remote Are you ready to enhance your skills and build your career in a rapidly evolving business climate? Are you looking for a career where professional development is embedded in your empl...
- Merged name snippet: (no stored evidence span or evidence chunk contains this exact name)
- Human: [ ] correct   [ ] wrong

## 12. Job: "Remote Stock & Options Trader: Firm-Funded Account + Coaching (Profit Share)" merged into "Remote Stock & Options Trader: Firm-Funded Account + Coaching (Profit Share) 8d Maverick Trading HQ: Salt Lake City, UT, USA Contract Anywhere in the World"

- Rule: `exact`
- Kept name snippet: (no stored evidence span or evidence chunk contains this exact name)
- Merged name snippet: (no stored evidence span or evidence chunk contains this exact name)
- Human: [ ] correct   [ ] wrong

## 13. Job: "EU Economic and Financial Policy Specialist" merged into "EU Economic and Financial Policy Specialist 19d QR 8 LTD HQ: London, United Kingdom Contract Anywhere in the World"

- Rule: `exact`
- Kept name snippet: (no stored evidence span or evidence chunk contains this exact name)
- Merged name snippet: https://weworkremotely.com/remote-jobs/qr-8-ltd-eu-economic-and-financial-policy-specialist | ...We are seeking an experienced EU Economic and Financial Policy Specialist to support research, analysis, and advisory work related to European Union economic governance, financial regulation, monetary policy, and macroec...
- Human: [ ] correct   [ ] wrong

## 14. Job: "Entry-Level Account Manager" merged into "Entry-Level Account ManagerNew NoGigiddy HQ: Atlanta, Georgia Featured Top 100 Contract Anywhere in the World"

- Rule: `exact`
- Kept name snippet: (no stored evidence span or evidence chunk contains this exact name)
- Merged name snippet: https://weworkremotely.com/remote-jobs/nogigiddy-entry-level-account-manager-4 | Entry-Level Account Manager
- Human: [ ] correct   [ ] wrong

## 15. Job: "Director, Customer Services" merged into "Director, Customer Services 5d Elation Health HQ: Remote Full-Time Anywhere in the World"

- Rule: `exact`
- Kept name snippet: (no stored evidence span or evidence chunk contains this exact name)
- Merged name snippet: (no stored evidence span or evidence chunk contains this exact name)
- Human: [ ] correct   [ ] wrong

## 16. Job: "Commercial General Liability Claims Representative - Property Damage/Garagekeepers" merged into "Commercial General Liability Claims Representative - Property Damage/GaragekeepersNew Berkshire Hathaway Direct Insurance Company HQ: United States Full-Time $50,000 - $74,999 USD USA Only"

- Rule: `exact`
- Kept name snippet: (no stored evidence span or evidence chunk contains this exact name)
- Merged name snippet: (no stored evidence span or evidence chunk contains this exact name)
- Human: [ ] correct   [ ] wrong

## 17. Job: "Enterprise Customer Success Manager 4d Samsara HQ: Remote Top 100 Full-Time Anywhere in the World" merged into "Enterprise Customer Success Manager"

- Rule: `exact`
- Kept name snippet: (no stored evidence span or evidence chunk contains this exact name)
- Merged name snippet: (no stored evidence span or evidence chunk contains this exact name)
- Human: [ ] correct   [ ] wrong

## 18. Job: "Work at Home Call Center Representative (Alabama Only)" merged into "Work at Home Call Center Representative (Alabama Only) 1d InfoCision Management Corporation HQ: Alabama, United States Full-Time $10,000 - $25,000 USD USA Only"

- Rule: `exact`
- Kept name snippet: (no stored evidence span or evidence chunk contains this exact name)
- Merged name snippet: (no stored evidence span or evidence chunk contains this exact name)
- Human: [ ] correct   [ ] wrong

## 19. Location: "US" merged into "United States of America"

- Rule: `alias`
- Kept name snippet: https://weworkremotely.com/remote-jobs/6sense-director-business-solutions | region: 🇺🇸 United States of America
- Merged name snippet: https://weworkremotely.com/remote-jobs/abnormal-head-of-ai-security | $100,000 or more USD
- Human: [ ] correct   [ ] wrong

## 20. Job: "Senior Analyst, Payment Integrity" merged into "Senior Analyst, Payment IntegrityNew Oscar Health HQ: Remote Full-Time USA Only"

- Rule: `exact`
- Kept name snippet: (no stored evidence span or evidence chunk contains this exact name)
- Merged name snippet: https://weworkremotely.com/remote-jobs/oscar-health-senior-analyst-payment-integrity-1 | Oscar Health is hiring a Senior Analyst, Payment Integrity
- Human: [ ] correct   [ ] wrong

