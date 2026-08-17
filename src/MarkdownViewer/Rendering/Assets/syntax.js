/*
 * Fenced-code highlighting.
 *
 * Every language compiles to a single alternation regex scanned in one pass, so a
 * keyword inside a string or a comment can never be re-highlighted — the classic
 * failure mode of naive replace-per-rule highlighters. Rule order is significance
 * order: comments, then strings, then everything else.
 *
 * Inner groups must always be non-capturing; the lexer maps capture group index
 * back to rule index.
 */
(() => {
  'use strict';

  const MAX_LENGTH = 200_000; // Past this, highlighting costs more than it is worth.

  const esc = (s) => s.replace(/[&<>]/g, (c) => (c === '&' ? '&amp;' : c === '<' ? '&lt;' : '&gt;'));

  const kw = (words) => String.raw`\b(?:` + words.trim().split(/\s+/).join('|') + String.raw`)\b`;

  // ---- shared fragments -----------------------------------------------------

  const NUM = String.raw`\b(?:0[xX][\da-fA-F_]+|0[bB][01_]+|0[oO][0-7_]+|\d[\d_]*(?:\.\d[\d_]*)?(?:[eE][+-]?\d+)?)\b`;
  const DQ = String.raw`"(?:[^"\\\n]|\\.)*"`;
  const SQ = String.raw`'(?:[^'\\\n]|\\.)*'`;
  const BACKTICK = '`(?:[^`\\\\]|\\\\.)*`';
  const SLASH_COMMENT = String.raw`//.*`;
  const HASH_COMMENT = String.raw`#.*`;
  const BLOCK_COMMENT = String.raw`/\*[\s\S]*?\*/`;
  const CALL = String.raw`\b[A-Za-z_]\w*(?=\s*\()`;

  /** C-family layout: block+line comments, quoted strings, numbers, keywords, types, calls. */
  const clike = (keywords, types, extra = []) => [
    ['comment', BLOCK_COMMENT],
    ['comment', SLASH_COMMENT],
    ...extra,
    ['string', DQ],
    ['string', SQ],
    ['number', NUM],
    ['keyword', kw(keywords)],
    ['type', kw(types)],
    ['func', CALL],
  ];

  // ---- languages ------------------------------------------------------------

  const LANGUAGES = {
    javascript: {
      rules: clike(
        `as const let var function class extends return if else for while do switch case
         break continue new delete typeof instanceof in of this super null undefined true
         false async await yield try catch finally throw import export from default static
         get set void debugger satisfies keyof infer readonly declare namespace enum
         interface type implements public private protected abstract override`,
        `string number boolean any unknown never object symbol bigint Array Promise Map Set
         Record Partial Date RegExp Error JSON Math`,
        [['string', BACKTICK]]),
    },

    python: {
      rules: [
        ['comment', HASH_COMMENT],
        ['string', String.raw`(?:[rbfu]{0,2})(?:"""[\s\S]*?"""|'''[\s\S]*?''')`],
        ['string', String.raw`(?:[rbfu]{0,2})(?:` + DQ + '|' + SQ + ')'],
        ['meta', String.raw`@[\w.]+`],
        ['number', NUM],
        ['keyword', kw(`def class return if elif else for while break continue pass import
          from as with try except finally raise lambda yield global nonlocal assert del in
          is not and or None True False async await match case self`)],
        ['type', kw(`int str float bool list dict set tuple bytes object Exception print len
          range enumerate zip open isinstance super type`)],
        ['func', CALL],
      ],
    },

    csharp: {
      rules: clike(
        `using namespace class struct interface enum record public private protected internal
         static readonly const void var new return if else foreach for while do switch case
         break continue try catch finally throw async await this base null true false override
         virtual abstract sealed partial get set is as in out ref params typeof nameof default
         where when yield lock file required init global operator implicit explicit checked
         unchecked stackalloc fixed unsafe delegate event add remove`,
        `int string bool double float decimal long short byte sbyte uint ulong ushort char
         object dynamic nint nuint Task List Dictionary IEnumerable Span ReadOnlySpan Nullable
         Action Func`,
        [['meta', String.raw`^\s*#\s*\w+.*`], ['string', String.raw`\$?@?"(?:[^"]|"")*"`]]),
    },

    java: {
      rules: clike(
        `public private protected class interface enum extends implements static final void new
         return if else for while do switch case break continue try catch finally throw throws
         import package this super null true false abstract synchronized volatile transient
         native instanceof assert default yield sealed permits record`,
        `int long double float boolean char byte short String List Map Set Optional Object
         Integer Long Double Boolean Exception var`,
        [['meta', String.raw`@\w+`]]),
    },

    cpp: {
      rules: clike(
        `alignas alignof asm auto break case catch class concept const consteval constexpr
         constinit const_cast continue co_await co_return co_yield decltype default delete do
         dynamic_cast else enum explicit export extern false for friend goto if inline mutable
         namespace new noexcept nullptr operator private protected public register
         reinterpret_cast requires return sizeof static static_assert static_cast struct switch
         template this thread_local throw true try typedef typeid typename union using virtual
         volatile while`,
        `bool char char8_t char16_t char32_t double float int long short signed unsigned void
         wchar_t size_t uint8_t uint16_t uint32_t uint64_t int8_t int16_t int32_t int64_t
         string vector map unordered_map set shared_ptr unique_ptr`,
        [['meta', String.raw`^\s*#\s*\w+.*`]]),
    },

    rust: {
      rules: clike(
        `as async await break const continue crate dyn else enum extern false fn for if impl in
         let loop match mod move mut pub ref return self Self static struct super trait true
         type unsafe use where while yield box`,
        `i8 i16 i32 i64 i128 isize u8 u16 u32 u64 u128 usize f32 f64 bool char str String Vec
         Option Result Box Rc Arc HashMap HashSet Some None Ok Err`,
        [['meta', String.raw`#!?\[[^\]]*\]`], ['meta', String.raw`'\w+\b`]]),
    },

    go: {
      rules: clike(
        `break case chan const continue default defer else fallthrough for func go goto if
         import interface map package range return select struct switch type var nil true false`,
        `string int int8 int16 int32 int64 uint uint8 uint16 uint32 uint64 uintptr float32
         float64 complex64 complex128 bool byte rune error any make len cap append copy delete
         panic recover`,
        [['string', BACKTICK]]),
    },

    sql: {
      flags: 'gmi',
      rules: [
        ['comment', String.raw`--.*`],
        ['comment', BLOCK_COMMENT],
        ['string', SQ],
        ['string', String.raw`"(?:[^"]|"")*"`],
        ['number', NUM],
        ['keyword', kw(`select from where insert into values update set delete create table
          alter drop index view join inner left right full outer cross on group by order having
          limit offset union all distinct as and or not null is in exists between like primary
          key foreign references default constraint unique check with case when then else end
          begin commit rollback transaction declare procedure function returns if while
          truncate grant revoke over partition row_number rank cast convert desc asc using
          add column temporary schema database trigger sequence`)],
        ['type', kw(`int integer bigint smallint tinyint decimal numeric float real double
          varchar nvarchar char nchar text ntext date datetime datetime2 time timestamp boolean
          bit binary varbinary uuid json jsonb serial`)],
        ['func', CALL],
      ],
    },

    bash: {
      rules: [
        ['comment', HASH_COMMENT],
        ['string', DQ],
        ['string', SQ],
        ['meta', String.raw`\$(?:\{[^}]*\}|[\w@*#?$!-]+)`],
        ['number', NUM],
        ['keyword', kw(`if then else elif fi for while until do done case esac function return
          in export local readonly source alias set unset shift eval exec trap exit break
          continue declare typeset select time`)],
        ['type', kw(`echo cd ls cp mv rm mkdir rmdir cat grep sed awk find xargs curl wget git
          docker kubectl npm node python pip make sudo chmod chown tar ssh scp printf read
          test true false`)],
        ['func', String.raw`^\s*[\w.-]+(?=\s*\(\s*\)\s*\{)`],
      ],
    },

    powershell: {
      rules: [
        ['comment', String.raw`<#[\s\S]*?#>`],
        ['comment', HASH_COMMENT],
        ['string', String.raw`@["'][\s\S]*?["']@`],
        ['string', DQ],
        ['string', SQ],
        ['meta', String.raw`\$(?:\{[^}]*\}|[\w:]+)`],
        ['number', NUM],
        ['keyword', kw(`if elseif else switch foreach for while do until break continue return
          function filter param begin process end try catch finally throw trap class enum
          in from exit inlinescript parallel sequence workflow data dynamicparam`)],
        ['type', String.raw`\[[\w.\[\]]+\]`],
        ['type', String.raw`\b(?:Get|Set|New|Remove|Add|Test|Write|Read|Start|Stop|Select|Where|ForEach|Out|Import|Export|Invoke|Convert|Join|Split|Copy|Move)-\w+`],
        ['meta', String.raw`(?:^|\s)-[A-Za-z]\w*\b`],
      ],
    },

    json: {
      rules: [
        ['keyword', DQ + String.raw`(?=\s*:)`],
        ['string', DQ],
        ['number', NUM],
        ['meta', kw('true false null')],
      ],
    },

    yaml: {
      rules: [
        ['comment', HASH_COMMENT],
        ['keyword', String.raw`^[ \t-]*[\w.$/-]+(?=\s*:)`],
        ['string', DQ],
        ['string', SQ],
        ['meta', String.raw`[&*][\w-]+`],
        ['meta', String.raw`^---$|^\.\.\.$`],
        ['number', NUM],
        ['type', kw('true false null yes no on off')],
      ],
    },

    xml: {
      rules: [
        ['comment', String.raw`<!--[\s\S]*?-->`],
        ['meta', String.raw`<!(?:DOCTYPE|\[CDATA\[)[\s\S]*?>`],
        ['meta', String.raw`<\?[\s\S]*?\?>`],
        ['keyword', String.raw`</?[\w:.-]+`],
        ['string', DQ],
        ['string', SQ],
        ['type', String.raw`\b[\w:.-]+(?=\s*=)`],
        ['keyword', String.raw`/?>`],
      ],
    },

    css: {
      rules: [
        ['comment', BLOCK_COMMENT],
        ['meta', String.raw`@[\w-]+`],
        ['string', DQ],
        ['string', SQ],
        ['type', String.raw`--[\w-]+`],
        ['keyword', String.raw`\b[a-z-]+(?=\s*:)`],
        ['number', String.raw`#[\da-fA-F]{3,8}\b`],
        ['number', String.raw`\b\d[\d.]*(?:px|em|rem|%|vh|vw|s|ms|fr|deg|ch|pt)?\b`],
        ['func', CALL],
      ],
    },

    ini: {
      rules: [
        ['comment', String.raw`^\s*[#;].*`],
        ['meta', String.raw`^\s*\[.*\]`],
        ['keyword', String.raw`^\s*[\w.$-]+(?=\s*=)`],
        ['string', DQ],
        ['string', SQ],
        ['number', NUM],
        ['type', kw('true false')],
      ],
    },

    diff: {
      rules: [
        ['comment', String.raw`^(?:diff|index|similarity|rename|new file|deleted file|---|\+\+\+).*`],
        ['meta', String.raw`^@@.*`],
        ['ins', String.raw`^\+.*`],
        ['del', String.raw`^-.*`],
      ],
    },
  };

  const ALIASES = {
    js: 'javascript', jsx: 'javascript', mjs: 'javascript', cjs: 'javascript',
    ts: 'javascript', tsx: 'javascript', typescript: 'javascript', node: 'javascript',
    py: 'python', python3: 'python',
    cs: 'csharp', 'c#': 'csharp', dotnet: 'csharp',
    c: 'cpp', 'c++': 'cpp', h: 'cpp', hpp: 'cpp', cc: 'cpp', objc: 'cpp',
    rs: 'rust', golang: 'go',
    sh: 'bash', shell: 'bash', zsh: 'bash', console: 'bash', terminal: 'bash', bat: 'bash',
    ps1: 'powershell', pwsh: 'powershell', posh: 'powershell',
    yml: 'yaml', json5: 'json', jsonc: 'json',
    html: 'xml', svg: 'xml', xhtml: 'xml', vue: 'xml', xaml: 'xml', csproj: 'xml',
    scss: 'css', less: 'css', sass: 'css',
    toml: 'ini', conf: 'ini', cfg: 'ini', properties: 'ini', env: 'ini',
    patch: 'diff',
    tsql: 'sql', plsql: 'sql', mysql: 'sql', postgres: 'sql', postgresql: 'sql', sqlite: 'sql',
  };

  // ---- lexer ----------------------------------------------------------------

  /** Compiles rules into one regex; returns a function turning source into HTML. */
  const compile = (language) => {
    const { rules, flags = 'gm' } = language;
    const pattern = new RegExp(rules.map(([, source]) => '(' + source + ')').join('|'), flags);
    const classes = rules.map(([name]) => name);

    return (code) => {
      let html = '';
      let cursor = 0;
      let match;
      pattern.lastIndex = 0;

      while ((match = pattern.exec(code)) !== null) {
        if (match[0] === '') {
          pattern.lastIndex++; // A zero-width match would spin forever.
          continue;
        }

        let group = 0;
        for (let i = 1; i < match.length; i++) {
          if (match[i] !== undefined) {
            group = i;
            break;
          }
        }

        html += esc(code.slice(cursor, match.index));
        html += '<span class="tok-' + classes[group - 1] + '">' + esc(match[0]) + '</span>';
        cursor = match.index + match[0].length;
      }

      return html + esc(code.slice(cursor));
    };
  };

  const compiled = new Map();

  const lexerFor = (name) => {
    const key = ALIASES[name] || name;
    const language = LANGUAGES[key];
    if (!language) return null;
    if (!compiled.has(key)) compiled.set(key, compile(language));
    return compiled.get(key);
  };

  /** Highlights every fenced block under root that declares a language we know. */
  window.highlightAll = (root) => {
    for (const block of root.querySelectorAll('pre > code[class*="language-"]')) {
      const name = (block.className.match(/language-([\w+#.-]+)/) || [])[1];
      if (!name) continue;

      const lexer = lexerFor(name.toLowerCase());
      const code = block.textContent || '';
      if (!lexer || code.length > MAX_LENGTH) continue;

      block.innerHTML = lexer(code);
    }
  };
})();
