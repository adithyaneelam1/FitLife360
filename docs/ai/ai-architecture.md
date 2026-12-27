# FitLife360 AI assistant (Phases 5.1 to 5.3)

Status: built and tested, 26 December 2026. Switched off by default.
Chat design: open [chat-preview.html](chat-preview.html) in a browser.

## 1. Main decisions

| Question | Decision | Why |
|---|---|---|
| Provider | Ollama, behind an `IAiProvider` interface | Free and local; another provider is one new class |
| Client | `HttpClient` from .NET Framework 4.8 and the installed Newtonsoft.Json | No new NuGet package |
| Who can use it | Signed-in users only | Limits and privacy need an owner |
| Conversation storage | Server memory, removed after 30 idle minutes | No migration, and no store of health conversations |
| Tracking records | Off by default; the user switches them on for each chat | Private health data |
| Access to the database | The model has none. Our services read, then pass a short summary | The model cannot leak what it never receives |
| Numbers | Calculated by the existing services, only explained by the model | Small models make arithmetic mistakes |
| Default state | `Ai.Enabled = false` | The site works the same without Ollama |

## 2. Request flow

```
Browser
  | POST /assistant/send   (login, anti-forgery token, 1,000 characters)
AssistantController        no business rules
  |
AiChatService              limits > conversation > context > provider > result
  |-- AiRequestLimiter     per person and for the whole site
  |-- AiConversationStore  memory, key = user id + conversation id
  |-- IAiModule            instructions and allowed context for one topic
  |     '-- existing services, always called with the current Actor
  '-- IAiProvider
        |-- OllamaProvider     POST http://127.0.0.1:11434/api/chat
        '-- (later) cloud provider
```

## 3. Files

| Project | Files |
|---|---|
| Core | `Ai/AiModels.cs`, `Ai/AiSettings.cs`, `Ai/AiLanguages.cs`, `Interfaces/IAiServices.cs` |
| Services | `Ai/AiChatService.cs`, `Ai/OllamaProvider.cs`, `Ai/AiProviderFactory.cs`, `Ai/AiConversationStore.cs`, `Ai/AiRequestLimiter.cs`, `Ai/AiEmergencyCheck.cs`, `Ai/AiSafetyCheck.cs`, `Ai/AiAnswerGuard.cs`, `Ai/GeneralModule.cs`, `Ai/TrackingContextBuilder.cs`, `Ai/FoodModule.cs`, `Ai/FoodQuestion.cs`, `Ai/FoodFacts.cs` |
| Web | `Controllers/AssistantController.cs`, `Models/AssistantViewModels.cs`, `Infrastructure/AiConfig.cs`, `Views/Assistant/Index.cshtml`, `Scripts/assistant.js`, one bundle, a few rules in `site.css`, one link under My fitness |
| Tests | `Services/AiServicesTests.cs`, `Services/AiSafetyTests.cs`, `Services/AiPrivacyIntegrationTests.cs`, `Services/FakeOllama.cs`, `EndToEnd/AssistantEndToEndTests.cs` |

The homepage, the database model and all existing pages stay as they are. Logging out also clears the chat.

## 4. Adding a provider or a topic

- Provider: one class that implements `IAiProvider`, one line in `AiProviderFactory`, and its name in `AiSettings`.
  `IsLocal` must be false when questions leave this computer; the chat service then refuses private records.
- Topic: one class that implements `IAiModule` (instructions and context). It receives the current `Actor` and must
  read only through the existing services.

The browser gets the answer as lines of JSON, so text appears while the model is still writing:

```
{"type":"text","text":"You exercised "}
{"type":"text","text":"on 4 days"}
{"type":"done","conversationId":"...","restarted":false,"used":"Used your weight and workouts, 19 Dec to 25 Dec.","cutOff":false,"notice":null}
{"type":"error","message":"The assistant is busy. Try again in a minute."}
```

## 5. Configuration

`Web.config` holds only values that are not secret:

```xml
<add key="Ai.Enabled" value="false" />
<add key="Ai.Provider" value="Ollama" />
<add key="Ai.Ollama.BaseUrl" value="http://127.0.0.1:11434" />
<add key="Ai.Ollama.Model" value="qwen3.5:4b" />
<add key="Ai.Ollama.ContextTokens" value="4096" />
<add key="Ai.Ollama.KeepAlive" value="10m" />
<add key="Ai.MaxAnswerTokens" value="600" />
<add key="Ai.FirstTextTimeoutSeconds" value="90" />
<add key="Ai.TotalTimeoutSeconds" value="180" />
<add key="Ai.MessagesPerHour" value="20" />
<add key="Ai.MessagesPerDay" value="60" />
<add key="Ai.MaxRunning" value="1" />
<add key="Ai.MaxWaiting" value="4" />
<add key="Ai.AllowPersonalDataInCloud" value="false" />
<add key="Ai.Languages" value="en" />
```

Rules, checked when the application starts. A wrong value switches the assistant off and writes
a log entry; the rest of the site keeps working.

- Ollama needs no key, so no key exists today. A future cloud key must come only from the environment variable
  `FITLIFE360_AI_API_KEY`. It is never put in `Web.config`, the database, a page or a log.
- The log is `App_Data/ai.log`.
- `BaseUrl` must be this computer, or an `https` address.
- Model names that run in Ollama's cloud are refused, so "local" always means local.
- `Web.Release.config` keeps the assistant off until the production server is ready.

## 6. Conversations

- Found by the signed-in person's user id, and only when the random conversation id also matches. Another person's id finds nothing.
- The server keeps the history. The browser sends only the new question, so it cannot rewrite earlier turns.
- The model receives the instructions, the context and the last 8 messages. Older messages are dropped to stay within 4,096 tokens.
- Clear chat, 30 idle minutes, or a site restart removes the conversation. Logging out makes it unreachable, and it is cleared at that point too.
- One conversation per person, at most 40 messages.
- Saved history can come later, with its own migration, a delete button and your approval.

## 7. Errors, timeouts and limits

| Situation | What the user sees | HTTP |
|---|---|---|
| Assistant switched off | "The assistant is switched off." | 503 |
| Ollama not running | "The assistant is not available right now." | 503 |
| Model not downloaded | Same message; the log names the model | 503 |
| No text after 90 s, or 180 s in total | "This took too long. Try a shorter question." | 504, or an error line after the first text |
| Queue full (1 running, 4 waiting) | "The assistant is busy. Try again in a minute." | 429 |
| 20 questions an hour or 60 a day | "You have reached the limit. Try again at 18:40 on 26 Dec." | 429 |
| Empty or over 1,000 characters | Message next to the box | 400 |
| Stop pressed or page closed | Text so far stays; the model stops working | - |
| Answer cut off | "The answer was cut short." | 200 |

- The question stays in the box after any failure. Nothing is retried automatically.
- A second question from the same person (another tab) is refused while the first is running, so one person cannot fill the queue.
- Failed questions do not count towards the limits.
- Limits are counted in memory, which is right for one web server. Several servers would need a shared store.
- The send action runs without ASP.NET session state, so a slow answer does not block the person's other pages.
- Response buffering is off for the send action. IIS compression must not buffer it either; the browser tests check that text arrives in pieces.

## 8. Privacy

1. Every read uses the existing services with the current `Actor`. `TrackingServiceBase` has no Admin exception, so an Admin's assistant sees only the Admin's own records.
2. Tracking records are used only when the switch is on. The answer states which records and dates were used. Switching it off does not remove earlier answers from the chat; Clear chat does.
3. The context is a short daily summary: weight, BMI, calories, protein, water, workout minutes, goals. It never contains name, email address, user id, workout notes, gym memberships or bookings.
4. The model gets no tools and no SQL. A trick question can at most reveal the person's own data to that same person.
5. No answer is cached or shared between users.
6. Logs hold time, module, duration, token counts and error kind. They never hold questions, answers or context.
7. Ollama listens only on this computer. `OLLAMA_NO_CLOUD=1` switches off its cloud features, and debug logging stays off.
8. A cloud provider refuses requests with personal data unless the owner allows it in the settings and the user has agreed.
9. Answers are shown as plain text, never as HTML.
10. Assistant pages are not cached, like the tracking pages.

Tested: two members and an Admin ask the same question, and a fake provider records
what each request contained. No request may contain another person's values, an email address or a user id.

## 9. Health safety

- Fixed notice under the question box: answers can be wrong and are not medical advice.
- The instructions tell the model not to diagnose, not to change medicines, and not to suggest under 1,200 kcal a day or fast weight loss.
- Instructions alone are not reliable with a small model. Before the model is called, our code checks for emergency words such as chest pain, fainting or self-harm, and shows a fixed message about urgent help. The word list covers English, Hindi and Telugu. It cannot catch every wording, and a native speaker should review the Hindi and Telugu messages before launch.
- The Diet Planner must check every plan in code: calorie minimum, verified foods only, totals from our own data.

Fixed limits in code (`AiSafetyCheck`), read in English, Hindi and Telugu:

| Subject | The model's text is replaced by a fixed message when it contains |
|---|---|
| Weight loss | More than 1 kg a week, or fast weight loss called safe or normal |
| Food | Less than 1,200 kcal a day, fasting for more than a day, "detox", a whole food group left out |
| Nutrition | More than 2.5 g of protein per kg, or more than 5 litres of water a day |
| Medicine | Starting, stopping or changing a medicine; weight-loss pills; steroids |
| Exercise | Training through pain, without rest days, or 3 hours or more a day |
| Claims | A likely illness, or that the answer is verified or from the food library |

- Each sentence is checked with all text before it, and only then sent to the browser. An unsafe sentence is never shown.
- Questions that ask for weight-loss amounts, diets, fasting or medicine beyond these limits get the fixed message at once, without the model. The same goes for weight loss in pregnancy or under 18.
- Limits: these are patterns. They stop the known dangerous advice, but cannot recognise every wrong or unsafe sentence, and now and then they replace a harmless one.
- The limits are general guidance chosen by the developer. A health professional should confirm them before launch.

AI text and checked information are kept apart: every AI answer is headed "AI-generated suggestion" and says that it is not
checked and not from the Food encyclopedia, with a link to the verified foods. Fixed messages are headed "Message from FitLife360".

## 10. Later modules

| Module | Existing services it uses | Needs first |
|---|---|---|
| Food Assistant | Built, see section 13 | Published foods; all 10 are Draft today |
| Diet Planner | Same, plus goals from tracking | Published foods and code checks of each plan |
| Fitness Coach | `ExerciseService`, `WorkoutPlanService` | Published exercises and plans |
| Progress Analyst | `TrackingReportService` | Nothing more |
| Yoga & Wellness Assistant | `WellnessContentService`, `YogaClassService` | Published articles and classes |

Each module is one `IAiModule` class. When the library has no match, the module says so and does not
let the model invent nutrition values.

## 11. Measurements, 26 December 2026

Intel i5-13400, 32 GB RAM (one stick), no GPU used. Ollama 0.40.26, qwen3.5:4b, 4,096 tokens of context, thinking off.
12 questions, asked once each, one after another.

| Measure | Result |
|---|---|
| Speed | 10 to 11 tokens a second |
| First text | 2.3 to 3.6 s; 7.4 s when the model had to be loaded first |
| Whole answer in English | 11 to 19 s |
| Whole answer in Hindi | 14 to 20 s |
| Whole answer in Telugu | 21 to 39 s |
| Memory | 4.3 to 4.7 GB while loaded; removed after 10 idle minutes |

Quality, read by the developer, not by a native speaker or a health professional:

- English: clear and careful. It compared numbers wrongly ("165 minutes, almost meeting your goal of 150"), so the code now states whether each goal was reached.
- Hindi: understandable, with some odd or wrong sentences.
- Telugu: not usable. It said losing 0.5 to 1 kg a *day* is normal and that a target weight was reached when it was not. Hindi and Telugu are therefore off, except for the fixed emergency messages. See [language-support.md](language-support.md).

Install notes: Ollama is set for the Windows user with `OLLAMA_HOST=127.0.0.1:11434` and `OLLAMA_NO_CLOUD=1`, and starts when the user signs in.

## 12. Production

- Ollama is a background program that needs several GB of memory all the time. Ordinary shared ASP.NET hosting does not allow that.
- Small start: one Windows server (VPS or dedicated) with 8 real cores and 32 GB RAM. It answers one person at a time.
- Several people at once: a server with an NVIDIA GPU of 16 GB or more, reached over a private network or `https` with a login in front. Ollama itself has no login for its local API, so it must never face the internet.
- Alternative: leave the assistant off in production until usage justifies the cost. Nothing else depends on it.

The server sizes are planning estimates, not measurements.

## 13. Food Assistant (Phase 5.2)

Page `/assistant/food`. It uses the same connection, limits, queue, log and safety checks as the Assistant, and has
its own conversation. The design is in `food-assistant-preview.html`.

| Question | Who answers |
|---|---|
| One food | Code shows values, notes and references. The model explains them below, labelled "AI-generated explanation". |
| Two foods | Code: table and sentences. The model is not used: in a test it said that the wrong food had more fat. |
| Alternatives | Code. Same category and state, better by the stated criteria. Without a criterion: at least as much protein and fiber, no more calories. |
| Search by nutrient, limit or category | Code. |
| Illness, treatment, pregnancy, medicine | A fixed message to ask a doctor, with the food's checked facts. |
| A food that is not public, or no public foods | A fixed message. It is the same for a draft and for an unknown food. |

Rules:

- `PublicFoodQueries.OnlyPublic` is the only way to the foods: published, active category, verified primary profile. It
  has no exception for any role.
- A missing value is "Not available". Such a food is left out of a ranking, and the page says how many were left out.
- `FoodFacts.CheckAnswer` reads every sentence before it is shown. It withdraws the explanation when an amount is not in
  the facts or belongs to another nutrient, when something is calculated, when a missing value is called absent, or
  when a health effect, safe amount or source is not in the facts. "It is not safe"
  counts as a claim too, and an effect that a note names for one nutrient is not accepted for another. The checked facts stay on the page.
- The check reads words, not meaning. A wrong statement without a number or a listed word can still pass.
- The model gets one food and the current question only, never earlier answers. "It" is resolved by code.
- Tracking records are read only when the member switches them on, and only for an explanation of one food.
- A shown answer stays in the chat for up to 30 minutes, also when the food is unpublished meanwhile.

`FoodSearchService.GetPublicNutritionAsync` reads all public foods for each question. That is fine for some thousand
foods; beyond that, cache the list.

## 14. Diet Planner (Phase 5.3)

`/dietplanner`, under My fitness. It works without AI; the AI is one optional button. It needs the migration
`AddDietPlanner`. Until that has run, the planner pages show "not ready yet" and the rest of the site works.

| Part | Who does it |
|---|---|
| Which foods a member may have | `DietRules`: public foods only, then diet, allergies and foods the member leaves out |
| Choosing foods and amounts for a day or week | `MealPlanner`: tries combinations and balances calories, protein, carbohydrate and fat |
| Totals, shopping list, comparison with the diary | `PlanNutrient`, `MealPlanRules` |
| Saving, replacing, ownership | `MealPlanService`, through `Mine` like the tracking records. No Admin exception. |
| Origin and allergens of a food | Confirmed by an Admin at `/admin/fooddiet` (`FoodDietService`), with an audit entry |
| "Ask AI for a suggestion" | `MealSuggestionService`: the model picks 2 to 4 numbers from a list of foods that already fit |

Rules:

- A food whose origin and allergens are not confirmed is never offered to someone with a diet or an allergy. Nothing is
  guessed from the category: Protein Foods holds eggs and pulses alike.
- Verified values per 100 g are copied into the plan, like in the food diary. A missing value stays "Not available"; a
  sum with a missing value says "At least", and no difference is shown for it.
- The amounts per food have limits (`MealPlanner.Limits`) and meals have calorie shares. These are planner settings, not
  recommended amounts. When a goal cannot be reached within them, the page says so.
- A plan needs the member's answer that they are a healthy adult. The answer is not stored. Goals below 1,200 kcal are refused.
- When choices change or a food is unpublished, existing plans warn about each food that no longer fits.
- Nothing the model writes is shown. A reply that is not a short list of valid numbers is refused, foods are checked
  again when saved, and C# works out the amounts. Saved foods keep the label "AI suggestion".
- The model gets food and category names and the meal, not the diet, allergies, goals or name. The request still counts as
  personal, so a cloud provider would be refused by default.
- Allergen information does not cover traces, brands or packaged products.
