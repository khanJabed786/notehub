const branchSelect = document.querySelector('select[name="BranchId"]');
const semesterSelect = document.querySelector('select[name="SemesterId"]');

if (branchSelect && semesterSelect) {
    const filterOptions = (select, predicate) => {
        for (const option of select.options) {
            if (option.value) {
                option.hidden = !predicate(option);
            }
        }
        if (select.selectedOptions[0]?.hidden) {
            select.value = "";
        }
    };

    const updateSemesters = () => {
        const selectedBranch = branchSelect.value;
        filterOptions(semesterSelect, option =>
            !selectedBranch || option.dataset.branch === selectedBranch);
    };

    branchSelect.addEventListener("change", updateSemesters);
    updateSemesters();
}

const packageBranch = document.querySelector('#package-branch');
const packageSemester = document.querySelector('#package-semester');
if (packageBranch && packageSemester) {
    const filterPackageNotes = () => {
        for (const note of document.querySelectorAll(".package-note-option")) {
            const matches = note.dataset.branch === packageBranch.value &&
                note.dataset.semester === packageSemester.value;
            note.hidden = !matches;
            if (!matches) {
                note.querySelector('input[type="checkbox"]').checked = false;
            }
        }
    };
    packageBranch.addEventListener("change", () => {
        for (const option of packageSemester.options) {
            if (option.value) {
                option.hidden = option.dataset.branch !== packageBranch.value;
            }
        }
        packageSemester.value = "";
        filterPackageNotes();
    });
    packageSemester.addEventListener("change", filterPackageNotes);
    if (packageBranch.value) {
        for (const option of packageSemester.options) {
            if (option.value) {
                option.hidden = option.dataset.branch !== packageBranch.value;
            }
        }
    }
    filterPackageNotes();
}
