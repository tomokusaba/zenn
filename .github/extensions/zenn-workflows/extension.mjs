import { defineWorkflow, joinSession } from "@microsoft/copilot-sdk/extension";

const articleWorkflow = defineWorkflow({
    meta: {
        name: "zenn-wcag-form-purpose",
        description:
            "Verify W3C sources, draft a Japanese Zenn article about WCAG conformance versus user goal achievement, review it, and produce an integrated final draft.",
        phases: [
            { title: "一次情報確認", detail: "WCAG仕様と補足ガイダンスの役割を確認する" },
            { title: "初稿執筆", detail: "著者の文体と指定構成でMarkdown記事を執筆する" },
            { title: "並列レビュー", detail: "事実・日本語・構成を独立にレビューする" },
            { title: "最終統合", detail: "指摘を反映した公開前ドラフトを作成する" },
        ],
        argsSchema: {
            type: "object",
            required: ["request", "repository", "sources"],
            properties: {
                request: { type: "string" },
                repository: { type: "string" },
                sources: { type: "array", items: { type: "string" } },
            },
        },
    },
    run: async (ctx) => {
        ctx.phase("一次情報確認");
        const sourceReview = await ctx.agent(
            `Work read-only in ${ctx.args.repository}. Inspect representative Zenn articles and verify these W3C primary sources: ${ctx.args.sources.join(", ")}. Return a concise evidence memo with exact supported claims, what is normative or informative, and safe wording. Do not copy a direct answer or draft from elsewhere.`,
            {
                label: "source-verification",
                agent: "primary-source-fact-checker",
                timeoutSeconds: 600,
            }
        );
        if (!sourceReview) {
            throw new Error("Primary-source verification failed.");
        }

        ctx.phase("初稿執筆");
        const draft = await ctx.agent(
            `Work read-only in ${ctx.args.repository}. Write a complete Japanese Zenn article as Markdown with YAML front matter matching the repository and these instructions:\n\n${ctx.args.request}\n\nUse this verified evidence memo:\n${sourceReview}\n\nKeep published false. Distinguish automated-test PASS, WCAG conformance evaluation including human evaluation, and actual task achievement. Do not invent real results or overstate WCAG limitations. Return only complete article Markdown ready to save.`,
            {
                label: "article-draft",
                agent: "zenn-tech-writer",
                timeoutSeconds: 900,
            }
        );
        if (!draft) {
            throw new Error("Article draft failed.");
        }

        ctx.phase("並列レビュー");
        const reviews = await ctx.parallel([
            () =>
                ctx.agent(
                    `Review this draft read-only for technical and primary-source accuracy. Check every WCAG 2.2, conformance, automated-testing, supplemental-guidance, and form-design claim against ${ctx.args.sources.join(", ")}. Flag overstatements, AA/AAA confusion, unsupported claims, and normative/informative conflation. Return actionable findings only.\n\n${draft}`,
                    {
                        label: "fact-review",
                        agent: "primary-source-fact-checker",
                        timeoutSeconds: 600,
                    }
                ),
            () =>
                ctx.agent(
                    `Review this Japanese Zenn draft read-only for Japanese proofreading, です・ます調 consistency, terminology, readability, punctuation, redundancy, and respectful accessibility language. Return a 修正前/修正後/理由 table where useful, followed by actionable findings.\n\n${draft}`,
                    {
                        label: "japanese-review",
                        agent: "japanese-proofreader",
                        timeoutSeconds: 600,
                    }
                ),
            () =>
                ctx.agent(
                    `Review this article read-only for narrative flow, chapter progression, reader guidance, duplication, emphasis, and whether the conclusion answers the introduction. Return actionable findings only.\n\n${draft}`,
                    {
                        label: "narrative-review",
                        agent: "narrative-flow-reviewer",
                        timeoutSeconds: 600,
                    }
                ),
        ]);

        ctx.phase("最終統合");
        const finalDraft = await ctx.agent(
            `Integrate valid findings from the reviews into the draft. Preserve the requested structure, source distinctions, and calm Japanese technical tone. Do not add unverified claims or real test results. Return only the complete revised Markdown article ready to save.\n\nDRAFT:\n${draft}\n\nFACT REVIEW:\n${reviews[0] || "No report"}\n\nJAPANESE REVIEW:\n${reviews[1] || "No report"}\n\nNARRATIVE REVIEW:\n${reviews[2] || "No report"}`,
            {
                label: "integrated-draft",
                agent: "zenn-tech-writer",
                timeoutSeconds: 900,
            }
        );
        if (!finalDraft) {
            throw new Error("Integrated draft failed.");
        }

        return {
            evidenceMemo: sourceReview,
            reviews: reviews.map((review) => review ?? null),
            articleMarkdown: finalDraft,
        };
    },
});

const removeReferenceWorkflow = defineWorkflow({
    meta: {
        name: "zenn-remove-unrelated-reference",
        description:
            "Remove an unrelated conference name and any implication from a Zenn article while preserving a concise fictional-example disclaimer.",
        phases: [
            { title: "不要言及の除去", detail: "固有名詞への言及を除去し、架空事例であることだけ残す" },
        ],
        argsSchema: {
            type: "object",
            required: ["file"],
            properties: {
                file: { type: "string" },
            },
        },
    },
    run: async (ctx) => {
        ctx.phase("不要言及の除去");
        const review = await ctx.agent(
            `Work read-only in the repository. Inspect ${ctx.args.file}. Find every mention or implication of a specific real conference identified in the article, user request, or review context. Propose a precise revision that removes the unrelated reference entirely while retaining a concise statement that the form is fictional. Return only an actionable summary and exact revised sentences.`,
            {
                label: "remove-unrelated-reference",
                agent: "japanese-proofreader",
                timeoutSeconds: 300,
            }
        );
        if (!review) {
            throw new Error("Revision review failed.");
        }
        return { review };
    },
});

const pruneEmphasisWorkflow = defineWorkflow({
    meta: {
        name: "zenn-prune-emphasis",
        description:
            "Reduce bold formatting in a Zenn article to only the central claims and final question.",
        phases: [{ title: "太字の選別", detail: "記事内の太字を論点中心のみに絞る" }],
        argsSchema: {
            type: "object",
            required: ["file"],
            properties: {
                file: { type: "string" },
            },
        },
    },
    run: async (ctx) => {
        ctx.phase("太字の選別");
        const review = await ctx.agent(
            `Review ${ctx.args.file} read-only. Select only truly central bold phrases: remove bold from setup details, table labels, and ordinary technical explanations. Keep emphasis only for the core conceptual distinction, main problem statement, acceptance conclusion, and final rhetorical question. Return the exact locations that should remain or lose bold.`,
            {
                label: "bold-emphasis-review",
                agent: "japanese-proofreader",
                timeoutSeconds: 300,
            }
        );
        if (!review) {
            throw new Error("Emphasis review failed.");
        }
        return { review };
    },
});

await joinSession({
    workflows: [
        articleWorkflow,
        removeReferenceWorkflow,
        pruneEmphasisWorkflow,
    ],
});
