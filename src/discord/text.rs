//! Discord and the existing API count UTF-16 code units, not UTF-8 bytes.
use unicode_segmentation::UnicodeSegmentation;

pub fn units(value: &str) -> usize {
    value.encode_utf16().count()
}

pub fn truncate(value: &str, max: usize) -> &str {
    let mut remaining = max;
    for (offset, cluster) in value.grapheme_indices(true) {
        let Some(next) = remaining.checked_sub(units(cluster)) else {
            return &value[..offset];
        };
        remaining = next;
    }
    value
}

fn escaped(value: &str) -> String {
    let mut result = String::with_capacity(value.len());
    for c in value.chars() {
        if "\\*_~`>|[]()#".contains(c) {
            result.push('\\');
        }
        result.push(c);
        if c == '@' {
            result.push('\u{200b}');
        }
    }
    result
}

pub fn sanitize(value: &str, max: usize) -> String {
    if max == 0 {
        return String::new();
    }
    let result = escaped(value);
    if units(&result) <= max {
        return result;
    }
    // Count escape characters before cutting so the last escape is always complete.
    let mut remaining = max - 1;
    let mut end = 0;
    for cluster in value.graphemes(true) {
        let escaped = escaped(cluster);
        let Some(next) = remaining.checked_sub(units(&escaped)) else {
            break;
        };
        remaining = next;
        end += escaped.len();
    }
    format!("{}…", &result[..end])
}

pub fn sanitize_without_emoji(value: &str, max: usize) -> String {
    use std::sync::LazyLock;
    static SYMBOLS: LazyLock<regex::Regex> = LazyLock::new(|| {
        regex::Regex::new(r"[\p{So}\p{Sk}\u{fe0f}\u{200d}\u{20e3}]").expect("symbol pattern")
    });
    sanitize(&SYMBOLS.replace_all(value, ""), max)
}

pub(super) fn post_name(title: &str, marker: &str) -> anyhow::Result<String> {
    let available = 100usize
        .checked_sub(units(marker) + 1)
        .filter(|&n| n > 0)
        .ok_or_else(|| anyhow::anyhow!("Forum marker exceeds the title limit"))?;
    let clean = title.replace(['\n', '\r'], " ");
    let title = truncate(clean.trim(), available).trim_end();
    Ok(if title.is_empty() {
        marker.to_owned()
    } else {
        format!("{title} {marker}")
    })
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn p03_u10_sanitize() {
        let text = "`code` **bold** ||spoiler|| [link](https://ex.net) @everyone";
        assert_eq!(
            sanitize(text, 200),
            "\\`code\\` \\*\\*bold\\*\\* \\|\\|spoiler\\|\\| \\[link\\]\\(https://ex.net\\) @\u{200b}everyone"
        );
        assert_eq!(sanitize_without_emoji("a🦀*👍🏻", 100), "a\\*");
    }

    #[test]
    fn p03_u11_ellipsis() {
        assert_eq!(sanitize("12345678😀", 9), "12345678…");
        assert_eq!(sanitize("a*bc", 3), "a…");
        assert_eq!(sanitize("*", 0), "");
    }

    #[test]
    fn p03_u12_full_graphemes() {
        assert_eq!(truncate("abc😀e\u{301}z", 7), "abc😀e\u{301}");
        assert_eq!(truncate("abc😀e\u{301}z", 6), "abc😀");
        assert_eq!(truncate("👩‍🚀", 4), "");
    }

    #[test]
    fn p03_u13_post_names() {
        let marker = "[rustkins-question:abc]";
        let title = post_name(&("Titre\r\n".to_string() + &"🦀".repeat(90)), marker).unwrap();
        assert!(units(&title) <= 100 && title.ends_with(marker));
        assert!(title.starts_with("Titre  🦀"));
        assert_eq!(post_name(" ", marker).unwrap(), marker);
        assert!(post_name("a", &"b".repeat(105)).is_err());
    }
}
