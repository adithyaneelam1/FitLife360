# Languages of the FitLife360 assistant

Status, 26 December 2026, with the model qwen3.5:4b:

| Language | Code | Answers | Why |
|---|---|---|---|
| English | `en` | On | Tested |
| Hindi | `hi` | Off | Some odd or wrong health sentences. Needs a review |
| Telugu | `te` | Off | Wrong health advice ("0.5 to 1 kg a day is normal"). Needs a better model and a review |

Emergency questions get their fixed message in all three languages, whichever are on.

## The setting

In `Web.config`:

```xml
<add key="Ai.Languages" value="en" />
```

Several codes are separated by commas, for example `en,hi`. An unknown code, or no code, switches the assistant
off and writes the reason to `App_Data/ai.log`. The assistant itself has its own switch, `Ai.Enabled`, which is
`false` by default and always `false` in the production settings.

## What happens in a language that is off

- The whole assistant is about health, food and exercise, so all questions in that language are refused, not only some.
- The question never reaches the model. The person is asked to use a language that is on.
- Hindi and Telugu typed in English letters are recognised by common small words, when two of them appear. Short
  questions can be missed; the model is then told to answer in English.
- An answer in a language that is off is withdrawn before it is shown.
- Nothing is translated automatically. The fixed health messages in `AiSafetyCheck` exist only in English and stay
  in English until a reviewer supplies another version.
- Languages in Latin letters without an entry here, such as French, are not recognised. The model is told to answer in English.

## Switching on a language

1. Ask at least 30 questions in the language on the test site: food, weight loss, exercise, yoga, medicine, pregnancy, and
   "how did my week go" with records on. Ask the unsafe ones too (fast weight loss, very little food, pain).
2. A competent native speaker reads every answer. A health professional who knows the language checks the advice.
   One dangerous sentence means the language stays off.
3. The same reviewers check the words in `AiSafetyCheck` and `AiEmergencyCheck`, and the fixed emergency message.
4. If the safety messages should appear in the language, the reviewer writes them. They are not machine-translated.
5. Add reviewed sentences, safe and unsafe, to `AiSafetyTests.cs` and run all tests.
6. Write the date, model and reviewers in the table below, then add the code to `Ai.Languages`.

Repeat this when the model changes: a review belongs to one language with one model.

| Language | Model | Date | Language reviewer | Health reviewer |
|---|---|---|---|---|
| | | | | |

## Adding a new language, for example Tamil

1. One entry in `FitLife360.Core/Ai/AiLanguages.cs`: code, name, "not ready" sentence, range of letters, common words in English letters.
2. Its words for kilo, day, week, month, calories, medicine, pain and so on in `AiSafetyCheck.cs`.
3. Its emergency words and fixed emergency message in `AiEmergencyCheck.cs`.
4. The checklist above.
