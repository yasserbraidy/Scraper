# Merge check: 20 entity merges (hand check)

Seed: **20261216** (`MERGE_SEED=20261216 node scripts/merge-check.mjs` rebuilds this selection from the same database).

Source: `kg_merge_log` (87 merges in total: exact 64, llm 14, alias 9). Excluded: Job nodes whose names carry listing-card text and nodes without any stored evidence, 64 merges. Eligible: 23 merges (Location 14, Skill 9); 20 drawn with the seed.

For each row: the kept node, the name merged into it, the rule, and one source snippet per name (evidence span if one contains the name, otherwise the text of an evidence chunk of the kept node).
Tick **Human**: correct = the two names are the same real-world entity; wrong = they are different entities.

## 1. Skill: "GCP" merged into "Google Cloud"

- Rule: `alias`
- Kept name snippet: https://www.arbeitnow.com/jobs/companies/0g/remote-senior-devops-engineer-314207 | span: "Our platform runs on five providers: Google Cloud"
- Merged name snippet: https://weworkremotely.com/remote-jobs/proxify-ab-senior-data-engineer-5 | span: "Familiarity with cloud platforms (AWS, GCP, or Azure)."
- Human: [ ] correct   [ ] wrong

## 2. Skill: "BigQuery" merged into "Google BigQuery"

- Rule: `llm`
- Kept name snippet: https://weworkremotely.com/remote-jobs/proxify-ab-senior-data-engineer-5 | span: "Experience with data warehouse platforms (e.g., Amazon Redshift, Google BigQuery, Snowflake)."
- Merged name snippet: https://www.arbeitnow.com/jobs/companies/skdse/data-analyst-all-genders-munich-bavaria-479535 | span: "Familiarity with modern data stack tools (e.g., Snowflake, dbt, BigQuery)."
- Human: [ ] correct   [ ] wrong

## 3. Skill: "SIEM" merged into "SIEM/SOAR"

- Rule: `llm`
- Kept name snippet: https://www.arbeitnow.com/jobs/companies/artemis/remote-senior-account-executive-enterprise-69563 | span: "Background in AI/ML-driven security, SIEM/SOAR, detection and response, or cloud security platforms."
- Merged name snippet: https://www.arbeitnow.com/jobs/companies/artemis/remote-senior-account-executive-enterprise-69563 | span: "Background in AI/ML-driven security, SIEM/SOAR, detection and response, or cloud security platforms."
- Human: [ ] correct   [ ] wrong

## 4. Skill: "Software Localization" merged into "localization"

- Rule: `llm`
- Kept name snippet: https://www.arbeitnow.com/jobs/companies/lilt-production/linguist-shona-ui-technical-marketing-remote-128387 | span: "excel at software localization"
- Merged name snippet: https://www.arbeitnow.com/jobs/companies/lilt-production/linguist-shona-ui-technical-marketing-remote-128387 | span: "excel at software localization"
- Human: [ ] correct   [ ] wrong

## 5. Skill: "Customer Service Skills" merged into "Customer Service"

- Rule: `llm`
- Kept name snippet: https://weworkremotely.com/remote-jobs/disabled-veteran-solutions-customer-service-agent-fully-remote | span: "experienced customer service professionals who are confident managing inbound calls, navigating multiple computer systems, solving problems, and providing accurate, compassionate assistance"
- Merged name snippet: https://weworkremotely.com/remote-jobs/nogigiddy-entry-level-account-manager-4 | chunk text: "... - Communication Skills: Exceptional verbal and written communication skills. - Customer Service Skills: Strong ability to understand and meet client needs. - Organizational Skills: Ability to manage multiple tasks and prioritize effectively. - Interpersonal S..."
- Human: [ ] correct   [ ] wrong

## 6. Location: "U.S." merged into "United States of America"

- Rule: `alias`
- Kept name snippet: https://weworkremotely.com/remote-jobs/6sense-director-business-solutions | span: "region: 🇺🇸 United States of America"
- Merged name snippet: https://weworkremotely.com/company/discord | span: "Discord HQ: Remote (U.S.)"
- Human: [ ] correct   [ ] wrong

## 7. Location: "München" merged into "Munich"

- Rule: `alias`
- Kept name snippet: https://www.arbeitnow.com/jobs/companies/agilerobotsse/senior-full-stack-developer-munich-bavaria-147876 | span: "Munich"
- Merged name snippet: https://www.arbeitnow.com/jobs/companies/alexander-thamm-gmbh/principal-devops-engineer-munich-223016 | span: "Standorte in München"
- Human: [ ] correct   [ ] wrong

## 8. Skill: "PowerPoint" merged into "MS PowerPoint"

- Rule: `llm`
- Kept name snippet: https://www.arbeitnow.com/jobs/companies/alixpartners/executive-recruiting-director-emea-490325 | span: "Proficiency in MS PowerPoint, Teams, Word, and Excel."
- Merged name snippet: https://www.arbeitnow.com/jobs/companies/alixpartners/executive-recruiting-director-emea-490325 | span: "Proficiency in MS PowerPoint, Teams, Word, and Excel."
- Human: [ ] correct   [ ] wrong

## 9. Location: "Atlanta, Georgia" merged into "Atlanta"

- Rule: `llm`
- Kept name snippet: https://weworkremotely.com/company/gusto-inc | span: "HQ: Atlanta, GA"
- Merged name snippet: https://weworkremotely.com/company/nogigiddy | span: "Atlanta, Georgia"
- Human: [ ] correct   [ ] wrong

## 10. Skill: "Postgres" merged into "PostgreSQL"

- Rule: `alias`
- Kept name snippet: https://www.arbeitnow.com/jobs/companies/alpha-software-gmbh/software-engineer-backend-security-und-infrastruktur-100-remote-berlin-432356 | span: "Gutes Wissen über Datenbanken und Datenmodellierung, zum Beispiel mit PostgreSQL"
- Merged name snippet: https://www.arbeitnow.com/jobs/companies/alpha-software-gmbh/software-engineer-backend-security-und-infrastruktur-100-remote-berlin-432356 | span: "Gutes Wissen über Datenbanken und Datenmodellierung, zum Beispiel mit PostgreSQL"
- Human: [ ] correct   [ ] wrong

## 11. Location: "Anywhere in the World" merged into "Remote"

- Rule: `alias`
- Kept name snippet: https://weworkremotely.com/company/kit | span: "Kit HQ: Remote"
- Merged name snippet: https://weworkremotely.com/remote-jobs/abnormal-enterprise-platform-engineer-emea | span: "region: Anywhere in the World"
- Human: [ ] correct   [ ] wrong

## 12. Location: "Frankfurt" merged into "Frankfurt am Main"

- Rule: `llm`
- Kept name snippet: https://www.arbeitnow.com/jobs/companies/veeamsoftware/remote-senior-sales-engineer-277198 | span: "Standort: Raum Frankfurt am Main, Gießen, Wiesbaden, Darmstadt"
- Merged name snippet: https://www.arbeitnow.com/jobs/companies/veeamsoftware/remote-senior-sales-engineer-277198 | span: "Standort: Raum Frankfurt am Main, Gießen, Wiesbaden, Darmstadt"
- Human: [ ] correct   [ ] wrong

## 13. Location: "London" merged into "London, England"

- Rule: `llm`
- Kept name snippet: https://weworkremotely.com/company/veracode | span: "Veracode HQ: London, England;"
- Merged name snippet: https://weworkremotely.com/company/veracode | span: "Veracode HQ: London, England;"
- Human: [ ] correct   [ ] wrong

## 14. Location: "New York, NY" merged into "New York"

- Rule: `llm`
- Kept name snippet: https://weworkremotely.com/remote-jobs/6sense-sr-manager-enterprise-analytics-g-a | span: "HQ: New York, NY"
- Merged name snippet: https://weworkremotely.com/remote-jobs/6sense-sr-manager-enterprise-analytics-g-a | span: "HQ: New York, NY"
- Human: [ ] correct   [ ] wrong

## 15. Location: "USA" merged into "United States of America"

- Rule: `alias`
- Kept name snippet: https://weworkremotely.com/remote-jobs/6sense-director-business-solutions | span: "region: 🇺🇸 United States of America"
- Merged name snippet: https://weworkremotely.com/company/onit | span: "Onit HQ: Remote - USA"
- Human: [ ] correct   [ ] wrong

## 16. Skill: "Excel" merged into "Microsoft Excel"

- Rule: `llm`
- Kept name snippet: https://www.arbeitnow.com/jobs/companies/access-destination-services/remote-portfolio-accountant-384566 | span: "Proficiency in Microsoft Excel"
- Merged name snippet: https://weworkremotely.com/remote-jobs/aecom-proposal-specialist-iii | span: "A strong working knowledge of Adobe Creative Cloud, including InDesign and Acrobat, as well as Microsoft Word, Excel and PowerPoint."
- Human: [ ] correct   [ ] wrong

## 17. Location: "US" merged into "United States of America"

- Rule: `alias`
- Kept name snippet: https://weworkremotely.com/remote-jobs/6sense-director-business-solutions | span: "region: 🇺🇸 United States of America"
- Merged name snippet: https://weworkremotely.com/company/celonis | span: "Celonis HQ: Remote, US"
- Human: [ ] correct   [ ] wrong

## 18. Location: "Pearland" merged into "Pearland, TX"

- Rule: `llm`
- Kept name snippet: https://weworkremotely.com/company/oasis-marketing-solutions | span: "Oasis Marketing Solutions HQ: Pearland, TX"
- Merged name snippet: https://weworkremotely.com/company/oasis-marketing-solutions | span: "Oasis Marketing Solutions HQ: Pearland, TX"
- Human: [ ] correct   [ ] wrong

## 19. Location: "Deutschland" merged into "Germany"

- Rule: `alias`
- Kept name snippet: https://weworkremotely.com/company/fivetran | span: "Fivetran HQ: Remote, Germany, EMEA"
- Merged name snippet: https://www.arbeitnow.com/jobs/companies/alpha-software-gmbh/software-engineer-backend-security-und-infrastruktur-100-remote-berlin-432356 | span: "Du sprichst mindestens verhandlungssicheres Deutsch und wohnst in Deutschland."
- Human: [ ] correct   [ ] wrong

## 20. Location: "San Francisco, CA" merged into "San Francisco"

- Rule: `llm`
- Kept name snippet: https://weworkremotely.com/remote-jobs/6sense-sr-manager-enterprise-analytics-g-a | span: "HQ: San Francisco, CA"
- Merged name snippet: https://weworkremotely.com/remote-jobs/6sense-sr-manager-enterprise-analytics-g-a | span: "HQ: San Francisco, CA"
- Human: [ ] correct   [ ] wrong

