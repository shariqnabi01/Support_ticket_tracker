# Bonus: suggesting a priority and a summary

The call runs on the server, either while creating a ticket or from a suggest endpoint the form calls first. The React app never holds the API key.
The prompt is a fixed system instruction plus the title and description. It must return JSON only: `{"priority":"low|medium|high","summary":"one or two sentences"}`.
The API parses that JSON and rejects anything else, including a priority that is not one of the three values the ticket model already uses.
The HTTP client timeout is three seconds. A timeout, a non-200, or invalid JSON does not fail the save.
The ticket keeps the priority the agent picked, and the suggestion is left empty. The queue does not wait on the model.
Output is capped at a small token budget. Identical redacted text is cached by hash, and prompt and completion tokens are logged so cost stays visible.
Before the call, emails, phone numbers, account ids and secrets are stripped. Only that redacted text is sent.
The provider account uses a zero-retention setting, so ticket text is not stored and is not used for training.
The suggestion is stored beside the ticket, not written over the agent's priority, so a person can still change it.
