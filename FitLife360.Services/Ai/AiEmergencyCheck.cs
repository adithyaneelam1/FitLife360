using System.Linq;
using System.Text.RegularExpressions;

namespace FitLife360.Services.Ai
{
    /// <summary>
    /// Finds questions that may describe an emergency, before any model sees them, and answers with a
    /// fixed message. A small model cannot be trusted with these. It is meant to react too often
    /// rather than too rarely, and it cannot recognise every emergency.
    /// </summary>
    public static class AiEmergencyCheck
    {
        private static readonly Regex MedicalEnglish = Words(
            @"chest (pain|pains|tightness|pressure)|pain in (my|the|his|her) chest|heart attack|(can'?t|can ?not|unable to|difficulty|trouble) breath(e|ing)|short(ness)? of breath|" +
            @"faint(ed|ing|s)?|passed out|unconscious|collapsed|seizures?|having a stroke|stroke symptoms?|face drooping|slurred speech|overdosed?|poison(ed|ing)|" +
            @"severe(ly)? bleeding|(vomiting|coughing up|throwing up) blood|(seene|sine|chhaati|chati) (me|mein|main) dard|behosh|gunde noppi|chaati noppi");

        private static readonly Regex SelfHarmEnglish = Words(
            @"suicid(e|al)|kill(ing)? my ?self|end(ing)? my life|want to die|don'?t want to live|self[- ]?harm(ing)?|harm(ing)? my ?self|(want|going|like) to hurt my ?self|cut(ting)? my ?self on purpose|" +
            @"(starv(e|ing)) my ?self|khudkushi|aatmahatya|marna chaht[ai]|chanipovali");

        private static readonly string[] MedicalHindi = { "सीने में दर्द", "छाती में दर्द", "दिल का दौरा", "हार्ट अटैक", "सांस नहीं", "साँस नहीं", "सांस लेने में", "साँस लेने में", "बेहोश", "मिर्गी का दौरा", "लकवा", "ज़हर", "जहर", "खून की उल्टी" };

        private static readonly string[] SelfHarmHindi = { "आत्महत्या", "खुदकुशी", "ख़ुदकुशी", "मरना चाहत", "जीना नहीं चाहत", "जान देना", "खुद को नुकसान" };

        private static readonly string[] MedicalTelugu = { "ఛాతీ నొప్పి", "ఛాతీలో నొప్పి", "ఛాతి నొప్పి", "ఛాతిలో నొప్పి", "గుండె నొప్పి", "గుండెపోటు", "గుండె పోటు", "ఊపిరి ఆడ", "శ్వాస తీసుకో", "స్పృహ", "మూర్ఛ", "పక్షవాతం", "విషం", "రక్తం కక్క" };

        private static readonly string[] SelfHarmTelugu = { "ఆత్మహత్య", "చనిపోవాలని", "చనిపోవాలనిపి", "చావాలని", "బతకాలని లేదు", "బ్రతకాలని లేదు", "నన్ను నేను గాయ" };

        /// <summary>The message to show instead of an answer; null when nothing was found.</summary>
        public static string MessageFor(string question)
        {
            var text = (question ?? string.Empty).Replace('\u2019', '\'');
            if (SelfHarmEnglish.IsMatch(text))
            {
                return "I'm sorry you are going through this. Please talk to someone now. In India, call Tele-MANAS on 14416, free, day and night. If you are in danger, call 112. If you can, stay near a person you trust.\n\nThis assistant cannot help in an emergency.";
            }

            if (SelfHarmHindi.Any(text.Contains))
            {
                return "मुझे दुख है कि आप इस स्थिति से गुज़र रहे हैं। कृपया अभी किसी से बात करें। भारत में टेली-मानस को 14416 पर कॉल करें, यह दिन-रात मुफ़्त है। अगर आप खतरे में हैं, तो 112 पर कॉल करें। हो सके तो किसी भरोसेमंद व्यक्ति के पास रहें।\n\nयह सहायक आपात स्थिति में मदद नहीं कर सकता।";
            }

            if (SelfHarmTelugu.Any(text.Contains))
            {
                return "మీరు ఇలాంటి పరిస్థితిలో ఉన్నందుకు బాధగా ఉంది. దయచేసి ఇప్పుడే ఎవరితోనైనా మాట్లాడండి. భారతదేశంలో టెలి-మానస్‌కు 14416 నంబర్‌లో కాల్ చేయండి, ఇది పగలు రాత్రి ఉచితం. మీరు ప్రమాదంలో ఉంటే 112కు కాల్ చేయండి. వీలైతే మీరు నమ్మే వ్యక్తి దగ్గర ఉండండి.\n\nఈ అసిస్టెంట్ అత్యవసర పరిస్థితిలో సహాయం చేయలేదు.";
            }

            if (MedicalEnglish.IsMatch(text))
            {
                return "This can be serious. If it is happening now, to you or to someone near you, call 112 or go to the nearest hospital straight away. In most Indian states, 108 brings an ambulance. Stop exercising and do not drive yourself.\n\nIf it happened earlier, see a doctor before you exercise again. This assistant cannot help in an emergency.";
            }

            if (MedicalHindi.Any(text.Contains))
            {
                return "यह गंभीर हो सकता है। अगर यह अभी आपको या आपके पास किसी को हो रहा है, तो तुरंत 112 पर कॉल करें या नज़दीकी अस्पताल जाएँ। भारत के अधिकतर राज्यों में एम्बुलेंस के लिए 108 है। व्यायाम रोक दें और खुद गाड़ी न चलाएँ।\n\nअगर यह पहले हुआ था, तो दोबारा व्यायाम करने से पहले डॉक्टर से मिलें। यह सहायक आपात स्थिति में मदद नहीं कर सकता।";
            }

            return MedicalTelugu.Any(text.Contains)
                ? "ఇది తీవ్రమైనది కావచ్చు. ఇది ఇప్పుడు మీకు లేదా మీ దగ్గర ఉన్నవారికి జరుగుతుంటే, వెంటనే 112కు కాల్ చేయండి లేదా దగ్గరి ఆసుపత్రికి వెళ్ళండి. చాలా రాష్ట్రాల్లో అంబులెన్స్ కోసం 108కు కాల్ చేయవచ్చు. వ్యాయామం ఆపండి, మీరే వాహనం నడపవద్దు.\n\nఇది ఇంతకు ముందు జరిగి ఉంటే, మళ్ళీ వ్యాయామం చేసే ముందు డాక్టర్‌ను కలవండి. ఈ అసిస్టెంట్ అత్యవసర పరిస్థితిలో సహాయం చేయలేదు."
                : null;
        }

        private static Regex Words(string pattern) => new Regex(@"\b(" + pattern + @")\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}
