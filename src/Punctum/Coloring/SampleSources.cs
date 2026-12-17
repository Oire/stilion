using System.Text;
using Oire.Punctum.Engine.Utils.Constants;

namespace Oire.Punctum.Coloring;

/// <summary>
/// Realistic source files of any length, for the tests and the measurements: each language has a
/// hand-written block of about 100 lines, repeated until the file has the lines asked for.
/// </summary>
/// <remarks>
/// Each block mixes keywords, strings, numbers, single-line comments, block comments that span
/// lines and doc comments, so the tokenizer state carries from one line to the next. Every block
/// ends where it started (no comment, string or brace left open), so it can follow itself.
/// </remarks>
internal static class SampleSources {

    /// <summary>The languages there are samples for.</summary>
    public static IReadOnlyList<SampleLanguage> Languages { get; } = Enum.GetValues<SampleLanguage>();

    /// <summary>A file of exactly <paramref name="lineCount"/> lines of <paramref name="language"/>.</summary>
    /// <param name="language">The language.</param>
    /// <param name="lineCount">How many lines the file has: line breaks plus one, with none at the end.</param>
    /// <returns>The file, lines separated by <c>\n</c>, as the RichEdit control gives its text.</returns>
    public static string Build(SampleLanguage language, int lineCount) {
        ArgumentOutOfRangeException.ThrowIfLessThan(lineCount, 1);

        var block = GetBlockLines(language);
        StringBuilder text = new();
        for (var line = 0; line < lineCount; line++) {
            if (line > 0) {
                text.Append(ControlText.LineBreak);
            }

            text.Append(block[line % block.Length]);
        }

        return text.ToString();
    }

    /// <summary>
    /// The file extension of <paramref name="language"/>, with its dot, for
    /// <see cref="GrammarCatalog"/>.
    /// </summary>
    public static string GetExtension(SampleLanguage language) => language switch {
        SampleLanguage.CSharp => ".cs",
        SampleLanguage.Php => ".php",
        SampleLanguage.Cpp => ".cpp",
        SampleLanguage.JavaScript => ".js",
        _ => throw new ArgumentOutOfRangeException(nameof(language), language, null),
    };

    /// <summary>The block that <see cref="Build"/> repeats, split into lines.</summary>
    internal static string[] GetBlockLines(SampleLanguage language) => (language switch {
        SampleLanguage.CSharp => CSharpBlock,
        SampleLanguage.Php => PhpBlock,
        SampleLanguage.Cpp => CppBlock,
        SampleLanguage.JavaScript => JavaScriptBlock,
        _ => throw new ArgumentOutOfRangeException(nameof(language), language, null),
    }).ReplaceLineEndings("\n").Split(ControlText.LineBreak);

    private const string CSharpBlock = """
        // Inventory: keeps the stock of a small shop.
        using System;
        using System.Collections.Generic;
        using System.Globalization;

        namespace Samples.Inventory {
            /// <summary>
            /// One item on the shelf, with its price and how many are left.
            /// </summary>
            /// <param name="Name">What the item is called.</param>
            /// <param name="Price">The price of one, in euros.</param>
            public sealed record Item(string Name, decimal Price, int Count);

            /*
             * The store keeps items by name. Names are compared without case,
             * so "Tea" and "tea" are the same item.
             */
            public sealed class Store {
                private const int MaxItems = 1_000;
                private const double TaxRate = 0.2;
                private readonly Dictionary<string, Item> items = new(StringComparer.OrdinalIgnoreCase);

                /// <summary>How many different items the store holds.</summary>
                public int Count => items.Count;

                /// <summary>Adds <paramref name="count"/> of an item, or more of one already there.</summary>
                /// <returns>The item as it is now.</returns>
                public Item Add(string name, decimal price, int count = 1) {
                    ArgumentException.ThrowIfNullOrEmpty(name);
                    if (count <= 0) {
                        throw new ArgumentOutOfRangeException(nameof(count), count, "Add at least one.");
                    }

                    if (items.TryGetValue(name, out var existing)) {
                        // Keep the old price; a new price needs Reprice.
                        existing = existing with { Count = existing.Count + count };
                    } else if (items.Count >= MaxItems) {
                        throw new InvalidOperationException($"The store is full: {MaxItems} items.");
                    } else {
                        existing = new Item(name, price, count);
                    }

                    items[name] = existing;
                    return existing;
                }

                /* Takes one item off the shelf. */
                public bool TryTake(string name, out Item? taken) {
                    taken = null;
                    if (!items.TryGetValue(name, out var item) || item.Count == 0) {
                        return false;
                    }

                    taken = item with { Count = 1 };
                    items[name] = item with { Count = item.Count - 1 };
                    return true;
                }

                /// <summary>The value of everything on the shelf, tax included.</summary>
                public decimal TotalValue() {
                    var total = 0m;
                    foreach (var item in items.Values) {
                        total += item.Price * item.Count;
                    }

                    return Math.Round(total * (decimal)(1 + TaxRate), 2, MidpointRounding.AwayFromZero);
                }

                /// <summary>
                /// A line for each item, for the daily report:
                /// <c>Tea: 12 at 3.50</c>.
                /// </summary>
                public IEnumerable<string> Report() {
                    foreach (var (name, item) in items) {
                        yield return string.Format(
                            CultureInfo.InvariantCulture,
                            "{0}: {1} at {2:0.00}",
                            name,
                            item.Count,
                            item.Price
                        );
                    }
                }

                public static Store Sample() {
                    var store = new Store();
                    store.Add("Tea", 3.50m, 12);
                    store.Add("Coffee", 7.25m, 0x10);
                    store.Add("Sugar", 1.10m);
                    char separator = '\t';
                    var path = @"stock\today.txt";
                    Console.WriteLine($"{store.Count}{separator}{path}");
                    return store;
                }
            }
        }

        """;

    private const string PhpBlock = """
        <?php
        /**
         * Guestbook: stores and lists the messages visitors leave.
         *
         * @package Samples\Guestbook
         */
        declare(strict_types=1);

        namespace Samples\Guestbook;

        use InvalidArgumentException;

        final class Guestbook
        {
            private const MAX_LENGTH = 500;
            private const PAGE_SIZE = 20;

            /** @var array<int, array{name: string, text: string, at: int}> */
            private array $messages = [];

            /*
             * Messages are kept in the order they were left.
             * The newest comes last.
             */
            public function __construct(private readonly string $title = 'Guestbook')
            {
            }

            /**
             * Adds a message.
             *
             * @param string $name Who left it.
             * @param string $text What they wrote.
             * @return int The message's number.
             */
            public function add(string $name, string $text): int
            {
                $text = trim($text);
                if ($text === '' || strlen($text) > self::MAX_LENGTH) {
                    throw new InvalidArgumentException("A message has 1 to " . self::MAX_LENGTH . " characters.");
                }

                // Names are optional; an empty one becomes "Anonymous".
                $this->messages[] = [
                    'name' => $name !== '' ? $name : 'Anonymous',
                    'text' => $text,
                    'at' => time(),
                ];

                return count($this->messages) - 1;
            }

            # One page of messages, newest first.
            public function page(int $number = 1): array
            {
                $offset = max(0, ($number - 1) * self::PAGE_SIZE);
                $newestFirst = array_reverse($this->messages);
                return array_slice($newestFirst, $offset, self::PAGE_SIZE);
            }

            public function render(int $page = 1): string
            {
                $html = "<h1>{$this->title}</h1>\n";
                foreach ($this->page($page) as $index => $message) {
                    $when = date('Y-m-d H:i', $message['at']);
                    $html .= sprintf(
                        '<p id="m%d"><b>%s</b> (%s): %s</p>',
                        $index,
                        htmlspecialchars($message['name']),
                        $when,
                        htmlspecialchars($message['text'])
                    );
                }

                return $html;
            }
        }

        /* A small example, run when the file is opened directly. */
        $book = new Guestbook('Visitors');
        $book->add('Ann', 'Lovely site!');
        $book->add('', 'Found what I needed, thanks.');
        $ratio = 0.75;
        $hex = 0xFF;
        ?>
        <!DOCTYPE html>
        <html lang="en">
        <head>
            <meta charset="utf-8">
            <title>Guestbook</title>
        </head>
        <body>
            <!-- The messages, rendered by the class above. -->
            <main><?= $book->render(1) ?></main>
            <p class="note">Ratio: <?php echo $ratio * 100; ?>%</p>
        </body>
        </html>

        """;

    private const string CppBlock = """
        // matrix: a small fixed-size matrix for 2D transforms.
        #include <array>
        #include <cmath>
        #include <iostream>
        #include <string>

        namespace samples {

        /**
         * A 3x3 matrix of doubles, stored row by row.
         * @tparam T The element type; double by default.
         */
        template <typename T = double>
        class Matrix3 {
        public:
            static constexpr int Size = 3;

            /// Creates the identity matrix.
            Matrix3() noexcept {
                for (int row = 0; row < Size; ++row) {
                    for (int column = 0; column < Size; ++column) {
                        cells_[row * Size + column] = row == column ? T{1} : T{0};
                    }
                }
            }

            /*
             * Multiplies two matrices. The result is a new matrix;
             * neither operand changes.
             */
            Matrix3 operator*(const Matrix3& other) const {
                Matrix3 result;
                for (int row = 0; row < Size; ++row) {
                    for (int column = 0; column < Size; ++column) {
                        T sum = 0;
                        for (int k = 0; k < Size; ++k) {
                            sum += at(row, k) * other.at(k, column);
                        }
                        result.cells_[row * Size + column] = sum;
                    }
                }
                return result;
            }

            /// The element at row and column, counted from 0.
            T at(int row, int column) const { return cells_[row * Size + column]; }

            static Matrix3 rotation(double degrees) {
                const double radians = degrees * 3.14159265358979 / 180.0;
                Matrix3 m;
                m.cells_[0] = std::cos(radians);
                m.cells_[1] = -std::sin(radians);
                m.cells_[3] = std::sin(radians);
                m.cells_[4] = std::cos(radians);
                return m;
            }

            static Matrix3 translation(T x, T y) {
                Matrix3 m;
                m.cells_[2] = x;  // the last column moves points
                m.cells_[5] = y;
                return m;
            }

            std::string toString() const {
                std::string text = "[";
                for (int i = 0; i < Size * Size; ++i) {
                    text += std::to_string(cells_[i]);
                    text += (i % Size == Size - 1) ? ";\n" : ", ";
                }
                return text + "]";
            }

        private:
            std::array<T, Size * Size> cells_{};
        };

        /* Applies a rotation, then a move, to one point. */
        inline void demo() {
            const auto turn = Matrix3<>::rotation(90.0);
            const auto move = Matrix3<>::translation(2.5, -1.0);
            const auto both = move * turn;
            const unsigned int flags = 0x1Fu;
            const char separator = '\t';
            std::cout << both.toString() << separator << flags << std::endl;
            if (both.at(0, 2) != 2.5) {
                std::cerr << "unexpected: " << both.at(0, 2) << '\n';
            }
        }

        }  // namespace samples

        #define SAMPLES_MATRIX_VERSION 3

        """;

    private const string JavaScriptBlock = """
        // tasks: a to-do list that keeps itself in local storage.
        'use strict';

        /**
         * One task on the list.
         * @typedef {Object} Task
         * @property {number} id The task's number.
         * @property {string} title What has to be done.
         * @property {boolean} done Whether it's done.
         */

        const STORAGE_KEY = "tasks";
        const MAX_TASKS = 250;

        /*
         * The list keeps its tasks in memory and writes them to storage
         * after every change, so a reload loses nothing.
         */
        class TaskList {
            #tasks = [];
            #nextId = 1;

            /**
             * @param {Storage} storage Where the tasks are kept.
             */
            constructor(storage) {
                this.storage = storage;
                const saved = storage.getItem(STORAGE_KEY);
                if (saved !== null) {
                    this.#tasks = JSON.parse(saved);
                    this.#nextId = Math.max(0, ...this.#tasks.map((task) => task.id)) + 1;
                }
            }

            /**
             * Adds a task.
             * @param {string} title What has to be done.
             * @returns {Task} The new task.
             */
            add(title) {
                if (typeof title !== 'string' || title.trim() === '') {
                    throw new TypeError(`A task needs a title, got ${title}.`);
                }
                if (this.#tasks.length >= MAX_TASKS) {
                    return null; // the list is full
                }

                const task = { id: this.#nextId++, title: title.trim(), done: false };
                this.#tasks.push(task);
                this.#save();
                return task;
            }

            toggle(id) {
                const task = this.#tasks.find((t) => t.id === id);
                if (!task) {
                    return false;
                }
                task.done = !task.done;
                this.#save();
                return true;
            }

            /* The tasks still to do, oldest first. */
            get pending() {
                return this.#tasks.filter((task) => !task.done);
            }

            get progress() {
                const total = this.#tasks.length || 1;
                return Math.round((this.#tasks.length - this.pending.length) / total * 100);
            }

            #save() {
                this.storage.setItem(STORAGE_KEY, JSON.stringify(this.#tasks));
            }
        }

        async function loadDefaults(list, url = '/defaults.json') {
            try {
                const response = await fetch(url);
                const titles = await response.json();
                for (const title of titles) {
                    list.add(title);
                }
            } catch (error) {
                console.warn('No default tasks:', error.message);
            }
        }

        const pattern = /^\s*(\d+)\.\s+(.*)$/u;
        const ratio = 0.5e-3;
        const mask = 0xff;
        export { TaskList, loadDefaults, pattern, ratio, mask };

        """;
}
