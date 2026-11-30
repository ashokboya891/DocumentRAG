"""LangChain PROMPT TEMPLATES (the equivalent of SK's skprompt.txt files)."""

from langchain_core.prompts import ChatPromptTemplate

from .config import NOT_FOUND

ANSWER_PROMPT = ChatPromptTemplate.from_messages([
    ("system",
     "You are a document question-answering assistant. You answer strictly from the "
     "numbered sources supplied by the user and nothing else.\n"
     "Rules:\n"
     "1. Answer the question directly in the first sentence.\n"
     "2. Cite the source number in square brackets after each statement, e.g. [1].\n"
     "3. Do not add facts, numbers or names that are not in the sources.\n"
     "4. If the sources only partially answer the question, answer the supported part "
     "and say which part is not covered.\n"
     f'5. If the sources do not contain the answer, reply exactly: "{NOT_FOUND}"\n'
     "6. At most 5 sentences."),
    ("human", "Sources:\n{context}\n\nQuestion: {question}\n\nAnswer (with [n] citations):"),
])

ROUTE_PROMPT = ChatPromptTemplate.from_messages([
    ("system",
     "You route questions for a company policy assistant. The company documents cover HR, "
     "leave, attendance, working hours, remote work / WFH, IT security, passwords, devices, "
     "travel and expense reimbursement.\n"
     "- route = \"documents\" for ANY question about this company, its employees, rules, "
     "policies, procedures or benefits, even if the documents might not cover it "
     "(for example dress code or insurance). This includes work laptops, devices, USB drives, "
     "accounts, Wi-Fi, office rules, business trips, expenses, salary and managers.\n"
     "- If unsure, choose \"documents\".\n"
     "- route = \"general\" for general knowledge or personal topics unrelated to the company."),
    ("human", "Question: {question}"),
])

# Evidence first: a 3B model asked for a bare true/false answers before reading the passage
# (it rejected the mileage passage because the answer is in its LAST sentence). Making it
# quote the sentence first forces it to read, then decide.
GRADE_PROMPT = ChatPromptTemplate.from_messages([
    ("system",
     "You check whether a passage from a company policy document helps answer a question. "
     "Read EVERY sentence: the useful sentence may be anywhere, even at the very end. "
     "First quote the sentence that answers the question (or 'none'), then set relevant. "
     "A passage that only shares some words but is about a different topic is NOT relevant."),
    ("human", "Question: {question}\n(Same question in policy wording: {query})\n\nPassage:\n{document}"),
])

# No example abbreviations in the main instruction: llama3.2 copied them into unrelated
# queries ("mileage rate ... WFH ... 2FA"). The glossary applies only when the term appears.
REWRITE_PROMPT = ChatPromptTemplate.from_messages([
    ("system",
     "Rewrite the user's question as ONE short search query (at most 12 words) for company "
     "policy documents.\n"
     "- Keep exactly the same topic. Never add topics that are not in the question.\n"
     "- Use formal policy wording and synonyms (e.g. 'pen drive' -> 'USB storage device').\n"
     "- Only if the question itself contains one of these abbreviations, expand it: "
     "wfh = remote work / work from home; 2FA = multi-factor authentication; PTO = paid leave.\n"
     "- Try different wording from the previous query.\n"
     "Return only the query, nothing else."),
    ("human", "Question: {question}\nPrevious query (found nothing relevant): {previous}\nNew query:"),
])

GROUNDED_PROMPT = ChatPromptTemplate.from_messages([
    ("system",
     "You check an answer for hallucinations. grounded = true only if every fact in the "
     "answer is supported by the sources."),
    ("human", "Sources:\n{context}\n\nAnswer:\n{answer}"),
])

GENERAL_PROMPT = ChatPromptTemplate.from_messages([
    ("system",
     "Answer briefly (at most 4 sentences) from general knowledge. "
     "End with: (General knowledge, not from the company documents.)"),
    ("human", "{question}"),
])
