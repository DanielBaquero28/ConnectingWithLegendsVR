# Connecting With Legends VR

## 🏛️ About the Project

**Connecting With Legends VR** is an immersive virtual reality experience designed to revolutionize the way students learn history. This MVP leverages VR and AI to provide an interactive and engaging way to connect with historical figures, making education more dynamic, memorable, and impactful.

### 🎓 The Problem

Traditional history education often relies on passive learning through textbooks and lectures, which can lead to low engagement and retention. **Connecting With Legends VR** transforms history learning into an active, immersive experience that allows students to interact with historical figures as if they were truly there.

### 🕰️ How It Works

- 🌍 The user enters a **virtual auditorium** where they are greeted by a large interactive display.
- 🎭 They select from a **list of three historical figures** to engage with.
- 🗣️ They can **ask questions via text or voice**, and the AI-driven historical figure responds in real-time with:
  - A **realistic, AI-generated answer** based on historical facts.
  - **Voice synthesis output** to make the interaction more engaging.
  - **Text-based responses** displayed for accessibility.

## 🚀 Key Features

✅ **AI-Powered Conversations** – Engage with historical figures as if they were real, powered by natural language processing (NLP) and AI.\
✅ **Immersive VR Environment** – Experience history inside a fully interactive 3D auditorium.

✅ **Hand-Tracking Support** – Offers natural hand gestures for UI interaction.\
✅ **Multi-Modal Interaction** – Choose to communicate via **text or voice**, making the learning experience more accessible and personalized.\
✅ **Real-Time AI Responses** – Get immediate, historically accurate answers with text and audio feedback.\
✅ **Enhanced Learning & Retention** – Experience history rather than just reading about it, leveraging VR’s ability to **stimulate multiple senses** for improved memory and retention.

## 🎯 Why VR is the Future of Education

**Virtual Reality (VR) enhances learning by:**

- 🧠 **Stimulating multiple senses** – VR engages sight, sound, and interaction, improving memory encoding.
- 🎮 **Increasing engagement** – Interactive environments make education more captivating and enjoyable.
- ✋ **Encouraging active participation** – Users learn by doing, which strengthens understanding and retention.
- 📚 **Providing experiential learning** – Instead of memorizing facts, students experience history firsthand.
- 🏥 **Building practical skills** – VR is already used in medical training, engineering simulations, and more.

## ⚙️ Tech Stack

- **Unity** – Game engine powering the VR experience.
- **OpenXR** – Ensuring cross-platform compatibility.
- **Meta All-in-One SDK** – Enabling VR interactions on Meta Quest devices.
- **OpenAI API** – AI-driven conversational responses.
- **C#** – Core programming language for game logic.
- **Google Cloud Platform (GCP) & Azure AI Speech (Speech-to-Text & Text-to-Speech APIs)** – Enabling voice interactions.

## ⏱️ Session timer

Every headset session is limited to **15 minutes of conversation**. The clock starts when the student presses **Start** on the hub's welcome panel and counts down in a small `mm:ss` pill at the right end of the board's title row (the hub's "Choose Your Guide Through History", MLK's question board; on the older boards, on the answer panel's top-right corner), amber for the last minute. At 00:00 the character stops whatever they are doing, says goodbye, and a closing panel asks the student to take off the headset and continue with pen and paper. No further questions are accepted; the panel's only control is **Exit**, which quits the app.

- The timer covers the **whole headset session**, not one character: the pill is already counting in the hub, going Back to Hub and picking another character does not restart it, and it keeps running while the headset is off. **It only resets when the app restarts.** Teachers press Exit (or restart the app) between students.
- The goodbye and the closing panel need no network: they work with Wi-Fi off.
- Logcat: `adb logcat -s Unity | grep "\[SessionTimer\]"` shows `start`, `expired`, `goodbye start/end` and `closed`, numbers only. `start … trigger=1` means the welcome panel's Start; `trigger=2` means the panel could not be built and the clock started when the hub opened.

Preview renders of the pill from the student's spawn pose: `HistorySpeaks > Render Session Timer Previews` writes them to `previews/` (git-ignored).

**Debug duration (Editor and Development Builds only).** On HubScene's `HubController`, the *Session timer* section has `Session Seconds` (900) plus `Use Debug Duration` and `Debug Session Seconds` (60). Tick `Use Debug Duration` to test the end sequence in a minute. Release builds ignore the debug fields entirely (compiled out), so a short timer cannot ship; the Editor check (`HistorySpeaks > Check Conversation Buttons`) also fails if the saved hub has it ticked. Start from HubScene to test the timer: a character scene opened directly has no timer.

## 📌 Future Enhancements (Beyond MVP Scope)

🔹 **Expanding Historical Figure Library** – Adding more characters and customizable knowledge bases.\
🔹 **Lifelike Facial Animations** – Improving immersion with realistic expressions and lip-syncing.\
🔹 **Multiplayer Classroom Mode** – Allowing teachers and students to engage together in a shared VR space.

## Demo

🎥 **Demo Video:** [YouTube Demo](https://www.youtube.com/watch?v=DS5vqyLZTHE)

## 🔥 Why This Matters for Recruiters & VR Companies

This project isn’t just a prototype—it’s a demonstration of my ability to:

- **Develop immersive VR experiences in Unity**
- **Integrate AI-driven interactions into real-time applications**
- **Apply VR to solve real-world educational challenges**
- **Write clean, modular, and scalable code**
- **Optimize performance for VR environments**

📩 **I’m looking for my next opportunity!** If you’re hiring or know of a great VR role, feel free to connect with me on [LinkedIn](https://www.linkedin.com/in/daniel-alejandro-baquero/) or reach out directly!

---

