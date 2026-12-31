"""Full game, outage, server save, reversed joins and replay in all co-op sizes.

py -E -X utf8 Wimpeltal.Test/Web/multi_coop.py publish/web OUTPUT chrome firefox
Set WIMPELTAL_TEST_HUMANS to 2, 3 or 4 to run just one match per browser.
"""

from multi_four import run_matches


if __name__ == "__main__":
    run_matches({4: 7, 3: 5, 2: 5}, coop=True)
